using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Obedy
{
    public class MenuProvider
    {
        private readonly string _dataDir;
        private readonly JavaScriptSerializer _js = new JavaScriptSerializer();
        private readonly object _lock = new object();
        private MenuData _cached;
        private DateTime _cachedAt = DateTime.MinValue;

        static MenuProvider()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
        }

        public MenuProvider(string dataDir)
        {
            _dataDir = dataDir;
        }

        public MenuData GetMenu(DateTime date)
        {
            string ds = date.ToString("yyyy-MM-dd");
            lock (_lock)
            {
                if (_cached != null && _cached.date == ds && (DateTime.Now - _cachedAt).TotalMinutes < 20)
                    return _cached;
                try
                {
                    string html = Fetch(ds);
                    MenuData m = Parse(html, date);
                    if (m.categories.Count == 0)
                        m.error = "На сайте нет меню на эту дату";
                    _cached = m;
                    _cachedAt = DateTime.Now;
                    SaveCache(m);
                    return m;
                }
                catch (Exception ex)
                {
                    MenuData fromFile = LoadCache(ds);
                    if (fromFile != null)
                    {
                        fromFile.fromCache = true;
                        _cached = fromFile;
                        _cachedAt = DateTime.Now.AddMinutes(-19);
                        return fromFile;
                    }
                    return new MenuData
                    {
                        date = ds,
                        dayName = DayNameRu(date),
                        error = "Не удалось получить меню с сайта: " + ex.Message
                    };
                }
            }
        }

        private string Fetch(string ds)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(
                "https://dostavka-lastochka.ru/index.php?option=com_pbajax&format=raw&task=launchdate");
            req.Method = "POST";
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.ContentType = "application/x-www-form-urlencoded";
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ObedyServer/1.0";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            string body = "curdate=" + ds + "&mainpage=0";
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            req.ContentLength = bytes.Length;
            using (Stream s = req.GetRequestStream())
                s.Write(bytes, 0, bytes.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private MenuData Parse(string html, DateTime date)
        {
            MenuData menu = new MenuData
            {
                date = date.ToString("yyyy-MM-dd"),
                dayName = DayNameRu(date),
                note = ""
            };

            Match noteM = Regex.Match(html, "(?s)lanch_curdaytext[^>]*>(.*?)</div>");
            if (noteM.Success)
            {
                Match spanM = Regex.Match(noteM.Groups[1].Value, "(?s)<span[^>]*>(.*?)</span>");
                if (spanM.Success)
                    menu.note = Clean(spanM.Groups[1].Value);
            }

            MenuCategory category = null;
            Regex rx = new Regex(
                "(?s)<td[^>]*class=\"table_lanch_title\"[^>]*>(.*?)</td>|<tr\\s+class=\"trdata\\s*\"[^>]*>(.*?)</tr>",
                RegexOptions.IgnoreCase);
            foreach (Match m in rx.Matches(html))
            {
                if (m.Groups[1].Success)
                {
                    string catName = Clean(m.Groups[1].Value);
                    if (catName.Length > 0)
                    {
                        category = new MenuCategory { name = catName };
                        menu.categories.Add(category);
                    }
                }
                else if (category != null)
                {
                    MenuItem item = ParseItem(m.Groups[2].Value);
                    if (item != null)
                        category.items.Add(item);
                }
            }
            return menu;
        }

        private MenuItem ParseItem(string block)
        {
            Match nm = Regex.Match(block,
                "(?s)<td[^>]*>\\s*(.*?)\\s*<span[^>]*class=\"lanch_introtext\"[^>]*>(.*?)</span>");
            if (!nm.Success)
                return null;
            string name = Clean(nm.Groups[1].Value);
            if (name.Length == 0)
                return null;

            Match priceM = Regex.Match(block, "class=\"center tdprice\"[^>]*>\\s*([0-9]+)");
            Match weightM = Regex.Match(block, "class=\"center tdvalue\"[^>]*>\\s*([0-9]+)");
            Match idM = Regex.Match(block, "data-pid=\"([0-9]+)\"");
            if (!idM.Success)
                idM = Regex.Match(block, "data-trid=\"([0-9]+)\"");
            if (!idM.Success)
                return null;

            int price = 0, weight = 0, id = 0;
            int.TryParse(idM.Groups[1].Value, out id);
            if (priceM.Success) int.TryParse(priceM.Groups[1].Value, out price);
            if (weightM.Success) int.TryParse(weightM.Groups[1].Value, out weight);

            return new MenuItem
            {
                id = id,
                name = name,
                desc = Clean(nm.Groups[2].Value),
                price = price,
                weight = weight
            };
        }

        private static string Clean(string s)
        {
            if (s == null) return "";
            s = Regex.Replace(s, "<[^>]+>", " ");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, "\\s+", " ");
            return s.Trim();
        }

        public static string DayNameRu(DateTime d)
        {
            string[] days = { "Воскресенье", "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота" };
            return days[(int)d.DayOfWeek];
        }

        private string CachePath(string ds)
        {
            return Path.Combine(_dataDir, "menu_" + ds + ".json");
        }

        private void SaveCache(MenuData m)
        {
            try
            {
                Directory.CreateDirectory(_dataDir);
                File.WriteAllText(CachePath(m.date), _js.Serialize(m), new UTF8Encoding(false));
            }
            catch { }
        }

        private MenuData LoadCache(string ds)
        {
            try
            {
                string path = CachePath(ds);
                if (!File.Exists(path)) return null;
                return _js.Deserialize<MenuData>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch
            {
                return null;
            }
        }
    }
}

