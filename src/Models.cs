using System.Collections.Generic;

namespace Obedy
{
    public class Config
    {
        public int port = 8787;
        public string pin = "";
    }

    public class MenuItem
    {
        public int id;
        public string name = "";
        public string desc = "";
        public int price;
        public int weight;
    }

    public class MenuCategory
    {
        public string name = "";
        public List<MenuItem> items = new List<MenuItem>();
    }

    public class MenuData
    {
        public string date = "";
        public string dayName = "";
        public string note = "";
        public List<MenuCategory> categories = new List<MenuCategory>();
        public bool fromCache;
        public string error = "";
    }

    public class OrderLine
    {
        public int id;
        public int qty;
    }

    public class UserOrder
    {
        public string name = "";
        public List<OrderLine> items = new List<OrderLine>();
    }

    public class DayState
    {
        public string date = "";
        public bool closed;
        public List<UserOrder> orders = new List<UserOrder>();
    }

    public class OrderRequest
    {
        public string name = "";
        public List<OrderLine> items = new List<OrderLine>();
    }

    public class MenuResponse
    {
        public string date = "";
        public string dayName = "";
        public string note = "";
        public List<MenuCategory> categories = new List<MenuCategory>();
        public bool fromCache;
        public string error = "";
        public bool closed;
    }

    public class SimpleResponse
    {
        public bool ok;
        public string error = "";
    }

    public class SummaryItem
    {
        public int id;
        public string name = "";
        public string category = "";
        public int price;
        public int weight;
        public int qty;
        public int sum;
    }

    public class SummaryPerson
    {
        public string name = "";
        public List<SummaryItem> items = new List<SummaryItem>();
        public int total;
    }

    public class SummaryData
    {
        public string date = "";
        public string dayName = "";
        public bool closed;
        public List<SummaryItem> totals = new List<SummaryItem>();
        public List<SummaryPerson> people = new List<SummaryPerson>();
        public int grandTotal;
        public int peopleCount;
    }

    public class MyOrderResponse
    {
        public string name = "";
        public List<OrderLine> items = new List<OrderLine>();
    }
}

