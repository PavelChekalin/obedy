using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;

namespace Obedy
{
    public class MainForm : Form
    {
        private readonly AppContext _ctx;
        private HttpServer _server;
        private NotifyIcon _tray;
        private bool _exiting;
        private Label _lblStatus;

        public MainForm(AppContext ctx)
        {
            _ctx = ctx;
            Text = "Обеды — приём заказов";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(540, 340);
            Font = new Font("Segoe UI", 10F);
            BuildUi();
        }

        private void BuildUi()
        {
            Label title = new Label();
            title.Text = "Приём обеденных заказов";
            title.Font = new Font("Segoe UI", 14F, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(20, 16);
            Controls.Add(title);

            Label l1 = new Label();
            l1.Text = "Адрес для коллег — открыть в браузере на телефоне:";
            l1.AutoSize = true;
            l1.Location = new Point(20, 62);
            Controls.Add(l1);

            TextBox urls = new TextBox();
            urls.Multiline = true;
            urls.ReadOnly = true;
            urls.BackColor = Color.White;
            urls.Font = new Font("Consolas", 10.5F);
            urls.Location = new Point(20, 84);
            urls.Size = new Size(496, 54);
            urls.Text = GetUrls();
            urls.TabStop = false;
            Controls.Add(urls);

            Label l2 = new Label();
            l2.Text = "Код страницы сводки:";
            l2.AutoSize = true;
            l2.Location = new Point(20, 152);
            Controls.Add(l2);

            TextBox pin = new TextBox();
            pin.ReadOnly = true;
            pin.BackColor = Color.White;
            pin.Font = new Font("Segoe UI", 13F, FontStyle.Bold);
            pin.TextAlign = HorizontalAlignment.Center;
            pin.Location = new Point(230, 146);
            pin.Size = new Size(86, 30);
            pin.Text = _ctx.Config.pin;
            pin.TabStop = false;
            Controls.Add(pin);

            Button btnAdmin = new Button();
            btnAdmin.Text = "Открыть сводку";
            btnAdmin.Location = new Point(20, 192);
            btnAdmin.Size = new Size(190, 38);
            btnAdmin.Click += delegate {
                try { Process.Start("http://localhost:" + _ctx.Config.port + "/admin?pin=" + _ctx.Config.pin); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Ошибка"); }
            };
            Controls.Add(btnAdmin);

            Button btnHide = new Button();
            btnHide.Text = "Свернуть в трей";
            btnHide.Location = new Point(220, 192);
            btnHide.Size = new Size(160, 38);
            btnHide.Click += delegate { Hide(); };
            Controls.Add(btnHide);

            Label hint = new Label();
            hint.Text = "Закрытие окна сворачивает программу в трей — сервер продолжает работать. " +
                "Выход — через значок в трее.";
            hint.AutoSize = false;
            hint.Location = new Point(20, 242);
            hint.Size = new Size(496, 40);
            hint.ForeColor = Color.DimGray;
            Controls.Add(hint);

            _lblStatus = new Label();
            _lblStatus.Text = "Сервер работает";
            _lblStatus.AutoSize = true;
            _lblStatus.Location = new Point(20, 302);
            _lblStatus.ForeColor = Color.FromArgb(47, 111, 79);
            Controls.Add(_lblStatus);

            _tray = new NotifyIcon();
            _tray.Icon = SystemIcons.Application;
            _tray.Text = "Обеды — приём заказов";
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Открыть", null, delegate { ShowFromTray(); });
            menu.Items.Add("Выход", null, delegate { ExitApp(); });
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { ShowFromTray(); };
            _tray.Visible = true;
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ExitApp()
        {
            _exiting = true;
            try { if (_server != null) _server.Stop(); } catch { }
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            Close();
            Application.Exit();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _server = new HttpServer(_ctx);
            string err;
            if (!_server.Start(out err))
            {
                _lblStatus.Text = "Ошибка запуска: " + err;
                _lblStatus.ForeColor = Color.Firebrick;
                MessageBox.Show(this,
                    "Не удалось запустить сервер на порту " + _ctx.Config.port + ".\r\n" + err +
                    "\r\n\r\nВозможно, программа уже запущена или порт занят.",
                    "Обеды", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason != CloseReason.ApplicationExitCall)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (_server != null) _server.Stop();
            base.OnFormClosing(e);
        }

        private string GetUrls()
        {
            List<string> withGateway = new List<string>();
            List<string> all = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses.Count > 0;
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("127.") || ip.StartsWith("169.254.")) continue;
                        string url = "http://" + ip + ":" + _ctx.Config.port;
                        if (!all.Contains(url)) all.Add(url);
                        if (hasGateway && !withGateway.Contains(url)) withGateway.Add(url);
                    }
                }
            }
            catch { }
            List<string> list = withGateway.Count > 0 ? withGateway : all;
            if (list.Count == 0)
                list.Add("http://localhost:" + _ctx.Config.port);
            return string.Join("\r\n", list.ToArray());
        }
    }
}

