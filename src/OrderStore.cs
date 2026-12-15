using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Obedy
{
    public class OrderStore
    {
        private readonly string _dataDir;
        private readonly JavaScriptSerializer _js = new JavaScriptSerializer();
        private readonly object _lock = new object();
        private DayState _current;

        public OrderStore(string dataDir)
        {
            _dataDir = dataDir;
            _js.MaxJsonLength = 10 * 1024 * 1024;
        }

        private void EnsureToday()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (_current != null && _current.date == today)
                return;
            _current = null;
            string path = Path.Combine(_dataDir, "orders_" + today + ".json");
            if (File.Exists(path))
            {
                try
                {
                    DayState loaded = _js.Deserialize<DayState>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null && loaded.date == today)
                        _current = loaded;
                }
                catch { }
            }
            if (_current == null)
                _current = new DayState { date = today, closed = false, orders = new List<UserOrder>() };
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(_dataDir);
                string path = Path.Combine(_dataDir, "orders_" + _current.date + ".json");
                File.WriteAllText(path, _js.Serialize(_current), new UTF8Encoding(false));
            }
            catch { }
        }

        public bool IsClosed()
        {
            lock (_lock)
            {
                EnsureToday();
                return _current.closed;
            }
        }

        public void SetClosed(bool closed)
        {
            lock (_lock)
            {
                EnsureToday();
                _current.closed = closed;
                Save();
            }
        }

        public void Submit(string name, List<OrderLine> items)
        {
            lock (_lock)
            {
                EnsureToday();
                _current.orders.RemoveAll(delegate(UserOrder o) {
                    return string.Equals(o.name, name, StringComparison.OrdinalIgnoreCase);
                });

                Dictionary<int, int> merged = new Dictionary<int, int>();
                if (items != null)
                {
                    foreach (OrderLine line in items)
                    {
                        if (line == null || line.id <= 0 || line.qty <= 0) continue;
                        int qty = Math.Min(line.qty, 99);
                        if (merged.ContainsKey(line.id))
                            merged[line.id] = Math.Min(99, merged[line.id] + qty);
                        else
                            merged[line.id] = qty;
                    }
                }

                if (merged.Count > 0)
                {
                    UserOrder order = new UserOrder { name = name, items = new List<OrderLine>() };
                    foreach (KeyValuePair<int, int> kv in merged)
                        order.items.Add(new OrderLine { id = kv.Key, qty = kv.Value });
                    _current.orders.Add(order);
                }
                Save();
            }
        }

        public UserOrder GetUserOrder(string name)
        {
            lock (_lock)
            {
                EnsureToday();
                foreach (UserOrder o in _current.orders)
                {
                    if (string.Equals(o.name, name, StringComparison.OrdinalIgnoreCase))
                        return _js.Deserialize<UserOrder>(_js.Serialize(o));
                }
                return null;
            }
        }

        public DayState Snapshot()
        {
            lock (_lock)
            {
                EnsureToday();
                return _js.Deserialize<DayState>(_js.Serialize(_current));
            }
        }
    }
}

