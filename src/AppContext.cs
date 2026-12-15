using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Obedy
{
    public class AppContext
    {
        public readonly string BaseDir;
        public readonly string WwwDir;
        public readonly string DataDir;
        public readonly Config Config;
        public readonly MenuProvider Menu;
        public readonly OrderStore Store;
        private readonly JavaScriptSerializer _js = new JavaScriptSerializer();
        private readonly object _configLock = new object();

        public AppContext(string baseDir, string dataDir, int portOverride)
        {
            BaseDir = baseDir;
            WwwDir = Path.Combine(baseDir, "www");
            DataDir = string.IsNullOrEmpty(dataDir) ? Path.Combine(baseDir, "data") : dataDir;
            Directory.CreateDirectory(DataDir);
            _js.MaxJsonLength = 10 * 1024 * 1024;
            Config = LoadConfig();
            if (portOverride > 0)
                Config.port = portOverride;
            Menu = new MenuProvider(DataDir);
            Store = new OrderStore(DataDir);
        }

        private Config LoadConfig()
        {
            string path = Path.Combine(DataDir, "config.json");
            Config cfg = null;
            if (File.Exists(path))
            {
                try { cfg = _js.Deserialize<Config>(File.ReadAllText(path, Encoding.UTF8)); }
                catch { }
            }
            if (cfg == null)
                cfg = new Config();
            if (cfg.port <= 0 || cfg.port > 65535)
                cfg.port = 8787;
            if (string.IsNullOrEmpty(cfg.pin))
            {
                Random rnd = new Random();
                cfg.pin = rnd.Next(1000, 10000).ToString();
            }
            try
            {
                File.WriteAllText(path, _js.Serialize(cfg), new UTF8Encoding(false));
            }
            catch { }
            return cfg;
        }

        public void Log(string text)
        {
            try
            {
                File.AppendAllText(Path.Combine(DataDir, "server.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }

        public MenuResponse GetMenuResponse()
        {
            MenuData menu = Menu.GetMenu(DateTime.Now);
            MenuResponse resp = new MenuResponse
            {
                date = menu.date,
                dayName = menu.dayName,
                note = menu.note,
                categories = menu.categories,
                fromCache = menu.fromCache,
                error = menu.error,
                closed = Store.IsClosed()
            };
            return resp;
        }

        public SimpleResponse SubmitOrder(OrderRequest req)
        {
            SimpleResponse res = new SimpleResponse();
            if (req == null) { res.error = "Пустой запрос"; return res; }
            string name = (req.name ?? "").Trim();
            if (name.Length == 0) { res.error = "Введите имя"; return res; }
            if (name.Length > 50) { res.error = "Слишком длинное имя"; return res; }
            foreach (char ch in name)
            {
                if (char.IsControl(ch)) { res.error = "Недопустимые символы в имени"; return res; }
            }
            if (Store.IsClosed()) { res.error = "Приём заказа закрыт"; return res; }

            MenuData menu = Menu.GetMenu(DateTime.Now);
            if (menu.categories.Count == 0)
            {
                res.error = string.IsNullOrEmpty(menu.error) ? "Меню на сегодня недоступно" : menu.error;
                return res;
            }
            Dictionary<int, bool> allowed = new Dictionary<int, bool>();
            foreach (MenuCategory c in menu.categories)
                foreach (MenuItem it in c.items)
                    allowed[it.id] = true;

            List<OrderLine> clean = new List<OrderLine>();
            if (req.items != null)
            {
                foreach (OrderLine line in req.items)
                {
                    if (line == null) continue;
                    if (line.qty <= 0) continue;
                    if (!allowed.ContainsKey(line.id))
                    {
                        res.error = "Меню обновилось. Обновите страницу и проверьте заказ.";
                        return res;
                    }
                    clean.Add(line);
                }
            }

            Store.Submit(name, clean);
            res.ok = true;
            return res;
        }

        public MyOrderResponse GetMyOrder(string name)
        {
            MyOrderResponse res = new MyOrderResponse { name = name ?? "" };
            if (string.IsNullOrEmpty(name)) return res;
            UserOrder order = Store.GetUserOrder(name.Trim());
            if (order != null && order.items != null)
                res.items = order.items;
            return res;
        }

        public SummaryData GetSummary()
        {
            MenuData menu = Menu.GetMenu(DateTime.Now);
            DayState day = Store.Snapshot();
            SummaryData s = new SummaryData
            {
                date = day.date,
                dayName = MenuProvider.DayNameRu(DateTime.Now),
                closed = day.closed,
                totals = new List<SummaryItem>(),
                people = new List<SummaryPerson>()
            };

            Dictionary<int, MenuItem> byId = new Dictionary<int, MenuItem>();
            Dictionary<int, string> catById = new Dictionary<int, string>();
            foreach (MenuCategory c in menu.categories)
            {
                foreach (MenuItem it in c.items)
                {
                    byId[it.id] = it;
                    catById[it.id] = c.name;
                }
            }

            Dictionary<int, int> totals = new Dictionary<int, int>();
            foreach (UserOrder o in day.orders)
            {
                SummaryPerson p = new SummaryPerson { name = o.name, items = new List<SummaryItem>() };
                if (o.items != null)
                {
                    foreach (OrderLine line in o.items)
                    {
                        if (line.qty <= 0) continue;
                        MenuItem mi;
                        SummaryItem si = new SummaryItem { id = line.id, qty = line.qty };
                        if (byId.TryGetValue(line.id, out mi))
                        {
                            si.name = mi.name;
                            si.price = mi.price;
                            si.weight = mi.weight;
                            si.category = catById.ContainsKey(line.id) ? catById[line.id] : "";
                        }
                        else
                        {
                            si.name = "Позиция " + line.id;
                        }
                        si.sum = si.price * si.qty;
                        p.items.Add(si);
                        p.total += si.sum;
                        int was;
                        totals.TryGetValue(line.id, out was);
                        totals[line.id] = was + line.qty;
                    }
                }
                s.people.Add(p);
                s.grandTotal += p.total;
                s.peopleCount++;
            }

            // Итоги в порядке меню
            HashSet<int> added = new HashSet<int>();
            foreach (MenuCategory c in menu.categories)
            {
                foreach (MenuItem it in c.items)
                {
                    int qty;
                    if (totals.TryGetValue(it.id, out qty) && qty > 0)
                    {
                        s.totals.Add(new SummaryItem
                        {
                            id = it.id,
                            name = it.name,
                            category = c.name,
                            price = it.price,
                            weight = it.weight,
                            qty = qty,
                            sum = it.price * qty
                        });
                        added.Add(it.id);
                    }
                }
            }
            foreach (KeyValuePair<int, int> kv in totals)
            {
                if (added.Contains(kv.Key) || kv.Value <= 0) continue;
                s.totals.Add(new SummaryItem
                {
                    id = kv.Key,
                    name = "Позиция " + kv.Key,
                    qty = kv.Value
                });
            }
            return s;
        }

        public string Serialize(object obj)
        {
            return _js.Serialize(obj);
        }

        public T Deserialize<T>(string json)
        {
            return _js.Deserialize<T>(json);
        }
    }
}

