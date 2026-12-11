using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using LhmDashboard.Common;

namespace LhmDashboard.App
{
    public sealed class ServerConfigForm : Form
    {
        private readonly ComboBox _ipCombo;
        private readonly NumericUpDown _portBox;
        private readonly Button _findFreeBtn;
        private readonly CheckBox _restartLhmCheck;

        public string SelectedIp { get { return (_ipCombo.Text ?? "").Trim(); } }
        public int SelectedPort { get { return (int)_portBox.Value; } }
        public bool RestartLhm { get { return _restartLhmCheck.Checked; } }

        public ServerConfigForm(string currentIp, int currentPort)
        {
            Text = "LibreHardwareMonitor Server Configuration";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(430, 210);
            BackColor = Color.FromArgb(18, 22, 34);
            ForeColor = Color.FromArgb(232, 236, 244);
            Font = new Font("Segoe UI", 9.5f);

            var lblIp = new Label { Text = "Listener IP Address:", Location = new Point(18, 22), AutoSize = true };
            _ipCombo = new ComboBox
            {
                Location = new Point(160, 18),
                Width = 245,
                DropDownStyle = ComboBoxStyle.DropDown,
                BackColor = Color.FromArgb(26, 32, 48),
                ForeColor = ForeColor
            };

            List<string> ips = LhmConfigHelper.GetAvailableIpv4Addresses();
            foreach (string ip in ips)
                _ipCombo.Items.Add(ip);
            if (!_ipCombo.Items.Contains("*"))
                _ipCombo.Items.Add("*");

            _ipCombo.Text = string.IsNullOrWhiteSpace(currentIp) ? LhmConfigHelper.GetPreferredLocalIpv4() : currentIp;

            var lblPort = new Label { Text = "Listener Port:", Location = new Point(18, 62), AutoSize = true };
            _portBox = new NumericUpDown
            {
                Location = new Point(160, 58),
                Width = 110,
                Minimum = 1024,
                Maximum = 65535,
                Value = (currentPort >= 1024 && currentPort <= 65535) ? currentPort : 8085,
                BackColor = Color.FromArgb(26, 32, 48),
                ForeColor = ForeColor
            };

            _findFreeBtn = new Button
            {
                Text = "Find Free Port",
                Location = new Point(280, 57),
                Size = new Size(125, 27),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(38, 48, 72),
                ForeColor = ForeColor
            };
            _findFreeBtn.Click += (s, e) =>
            {
                int free = LhmConfigHelper.FindFreePort(SelectedIp, 8085);
                _portBox.Value = free;
            };

            _restartLhmCheck = new CheckBox
            {
                Text = "Update LibreHardwareMonitor config and restart its web server",
                Location = new Point(18, 104),
                AutoSize = true,
                Checked = true
            };

            var info = new Label
            {
                Text = "Dashboard will reload from http://<IP>:<Port>/data.json",
                Location = new Point(18, 132),
                AutoSize = true,
                ForeColor = Color.FromArgb(139, 148, 168),
                Font = new Font("Segoe UI", 8.5f)
            };

            var okBtn = new Button
            {
                Text = "Apply",
                DialogResult = DialogResult.OK,
                Location = new Point(242, 165),
                Size = new Size(80, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(53, 102, 232),
                ForeColor = Color.White
            };
            var cancelBtn = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                Location = new Point(328, 165),
                Size = new Size(80, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(38, 48, 72),
                ForeColor = ForeColor
            };

            AcceptButton = okBtn;
            CancelButton = cancelBtn;

            Controls.AddRange(new Control[]
            {
                lblIp, _ipCombo, lblPort, _portBox, _findFreeBtn,
                _restartLhmCheck, info, okBtn, cancelBtn
            });
        }
    }
}
