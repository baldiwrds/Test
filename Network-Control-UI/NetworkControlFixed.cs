using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace InternetAndIPControl
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                ShowStartupError(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                if (ex != null) WriteErrorLog(ex);
            };

            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                ShowStartupError(ex);
            }
        }

        private static void ShowStartupError(Exception ex)
        {
            string logPath = WriteErrorLog(ex);
            try
            {
                MessageBox.Show(
                    "Network Control could not start or encountered an unexpected error.\r\n\r\n" +
                    ex.GetType().FullName + ": " + ex.Message + "\r\n\r\nDetails were saved to:\r\n" + logPath,
                    "Network Control - Startup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        private static string WriteErrorLog(Exception ex)
        {
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkControl");
                Directory.CreateDirectory(folder);
                string logPath = Path.Combine(folder, "startup-error.log");
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine +
                    ex.ToString() + Environment.NewLine + new string('-', 72) + Environment.NewLine);
                return logPath;
            }
            catch { return "(could not write the log file)"; }
        }
    }

    internal sealed class MainForm : Form
    {
        private const string AdapterName = "乙太網路";
        private const string TeacherIp = "192.168.13.101";
        private const string InboundRuleName = "Block_Teacher_In";
        private const string OutboundRuleName = "Block_Teacher_Out";

        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 0x0002;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int attribute, ref int value, int valueSize);

        private void DragWindowFromHeader(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
        }

        private readonly AnimatedToggle networkToggle;
        private readonly AnimatedToggle firewallToggle;
        private readonly Label adapterStatus;
        private readonly Label internetStatus;
        private readonly Label firewallStatus;
        private readonly Label firewallDetail;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly System.Windows.Forms.Timer windowAnimationTimer;
        private int networkBusy;
        private int firewallBusy;
        private int refreshBusy;
        private bool closing;
        private bool nativeRoundedCorners;
        private bool minimizePending;
        private bool minimizedByAnimation;
        private bool closeAnimationStarted;
        private bool allowClose;

        private enum WindowAnimationMode
        {
            None,
            Minimize,
            Restore,
            Close
        }

        private WindowAnimationMode windowAnimationMode;

        public MainForm()
        {
            Text = "Network Control";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(760, 625);
            BackColor = Color.FromArgb(10, 16, 28);
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            DoubleBuffered = true;
            MouseDown += DragWindowFromHeader;

            // Compact custom window controls keep the app borderless and rounded.
            SoftButton minimizeButton = new SoftButton("—");
            minimizeButton.SetBounds(674, 13, 30, 27);
            minimizeButton.BaseColor = BackColor;
            minimizeButton.HoverColor = Color.FromArgb(42, 57, 77);
            minimizeButton.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            minimizeButton.Click += delegate { StartMinimizeAnimation(); };
            Controls.Add(minimizeButton);

            SoftButton closeButton = new SoftButton("×");
            closeButton.SetBounds(710, 13, 30, 27);
            closeButton.BaseColor = BackColor;
            closeButton.HoverColor = Color.FromArgb(190, 62, 74);
            closeButton.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            closeButton.Click += delegate { StartCloseAnimation(); };
            Controls.Add(closeButton);

            Label eyebrow = MakeLabel("NETWORK UTILITIES  /  CONTROL CENTER", 24, 18, 630, 18,
                8.5F, FontStyle.Bold, Color.FromArgb(104, 132, 165));
            Controls.Add(eyebrow);
            eyebrow.MouseDown += DragWindowFromHeader;

            Label heading = MakeLabel("Network control", 24, 39, 630, 42,
                25F, FontStyle.Bold, Color.FromArgb(240, 245, 252));
            Controls.Add(heading);
            heading.MouseDown += DragWindowFromHeader;

            Label subheading = MakeLabel("Manage your Ethernet connection and firewall rule", 25, 81, 630, 23,
                10F, FontStyle.Regular, Color.FromArgb(151, 168, 190));
            Controls.Add(subheading);
            subheading.MouseDown += DragWindowFromHeader;

            RoundedPanel networkCard = new RoundedPanel();
            networkCard.SetBounds(24, 125, 712, 218);
            networkCard.FillColor = Color.FromArgb(20, 30, 46);
            networkCard.BorderColor = Color.FromArgb(39, 55, 76);
            Controls.Add(networkCard);

            Label networkTitle = MakeLabel("INTERNET CONNECTION", 22, 18, 400, 22,
                9F, FontStyle.Bold, Color.FromArgb(118, 148, 183));
            networkCard.Controls.Add(networkTitle);

            Label adapterCaption = MakeLabel("Network adapter", 22, 58, 300, 18,
                9F, FontStyle.Regular, Color.FromArgb(147, 165, 188));
            networkCard.Controls.Add(adapterCaption);

            Label adapterNameLabel = MakeLabel(AdapterName, 22, 78, 360, 34,
                19F, FontStyle.Bold, Color.FromArgb(239, 244, 250));
            networkCard.Controls.Add(adapterNameLabel);

            adapterStatus = MakeLabel("Checking adapter status…", 22, 126, 430, 23,
                10F, FontStyle.Bold, Color.FromArgb(169, 184, 204));
            networkCard.Controls.Add(adapterStatus);

            internetStatus = MakeLabel("Internet connectivity: checking…", 22, 153, 440, 20,
                9F, FontStyle.Regular, Color.FromArgb(147, 165, 188));
            networkCard.Controls.Add(internetStatus);

            Label toggleCaption = MakeLabel("CONNECTION", 535, 76, 135, 18,
                8F, FontStyle.Bold, Color.FromArgb(118, 148, 183));
            toggleCaption.TextAlign = ContentAlignment.MiddleCenter;
            networkCard.Controls.Add(toggleCaption);

            networkToggle = new AnimatedToggle();
            networkToggle.SetBounds(548, 105, 108, 52);
            networkToggle.ToggleRequested += OnNetworkToggleRequested;
            networkCard.Controls.Add(networkToggle);

            Label toggleHint = MakeLabel("Tap to switch ON / OFF", 500, 166, 205, 18,
                8F, FontStyle.Regular, Color.FromArgb(125, 145, 170));
            toggleHint.TextAlign = ContentAlignment.MiddleCenter;
            networkCard.Controls.Add(toggleHint);

            RoundedPanel firewallCard = new RoundedPanel();
            firewallCard.SetBounds(24, 363, 712, 220);
            firewallCard.FillColor = Color.FromArgb(20, 30, 46);
            firewallCard.BorderColor = Color.FromArgb(39, 55, 76);
            Controls.Add(firewallCard);

            Label firewallTitle = MakeLabel("FIREWALL PROTECTION", 22, 18, 400, 22,
                9F, FontStyle.Bold, Color.FromArgb(118, 148, 183));
            firewallCard.Controls.Add(firewallTitle);

            Label firewallCaption = MakeLabel("Remote IP address", 22, 54, 300, 18,
                9F, FontStyle.Regular, Color.FromArgb(147, 165, 188));
            firewallCard.Controls.Add(firewallCaption);

            Label ipAddress = MakeLabel(TeacherIp, 22, 74, 340, 32,
                19F, FontStyle.Bold, Color.FromArgb(239, 244, 250));
            firewallCard.Controls.Add(ipAddress);

            firewallStatus = MakeLabel("Checking firewall rules…", 22, 119, 430, 22,
                10F, FontStyle.Bold, Color.FromArgb(169, 184, 204));
            firewallCard.Controls.Add(firewallStatus);

            firewallDetail = MakeLabel("Inbound: —     Outbound: —", 22, 145, 440, 18,
                9F, FontStyle.Regular, Color.FromArgb(147, 165, 188));
            firewallCard.Controls.Add(firewallDetail);

            Label firewallToggleCaption = MakeLabel("IP BLOCK", 535, 76, 135, 18,
                8F, FontStyle.Bold, Color.FromArgb(118, 148, 183));
            firewallToggleCaption.TextAlign = ContentAlignment.MiddleCenter;
            firewallCard.Controls.Add(firewallToggleCaption);

            firewallToggle = new AnimatedToggle();
            firewallToggle.SetBounds(548, 105, 108, 52);
            firewallToggle.ToggleRequested += OnFirewallToggleRequested;
            firewallCard.Controls.Add(firewallToggle);

            Label firewallToggleHint = MakeLabel("Tap to BLOCK / UNBLOCK", 500, 166, 205, 18,
                8F, FontStyle.Regular, Color.FromArgb(125, 145, 170));
            firewallToggleHint.TextAlign = ContentAlignment.MiddleCenter;
            firewallCard.Controls.Add(firewallToggleHint);

            Label footer = MakeLabel("Native Windows app  •  Administrator permission required", 24, 595, 712, 18,
                8F, FontStyle.Regular, Color.FromArgb(105, 125, 151));
            footer.TextAlign = ContentAlignment.MiddleCenter;
            Controls.Add(footer);

            refreshTimer = new System.Windows.Forms.Timer();
            refreshTimer.Interval = 3000;
            refreshTimer.Tick += delegate { RefreshStatuses(); };

            windowAnimationTimer = new System.Windows.Forms.Timer();
            windowAnimationTimer.Interval = 15;
            windowAnimationTimer.Tick += OnWindowAnimationTick;

            Shown += delegate
            {
                RefreshStatuses();
                refreshTimer.Start();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing && !allowClose)
                {
                    e.Cancel = true;
                    StartCloseAnimation();
                    return;
                }

                closing = true;
                refreshTimer.Stop();
                windowAnimationTimer.Stop();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            // Windows 11's compositor draws genuinely smooth native window corners.
            // On older Windows builds, use the rounded-region fallback.
            nativeRoundedCorners = false;
            try
            {
                if (Environment.OSVersion.Version.Build >= 22000)
                {
                    int preference = DWMWCP_ROUND;
                    nativeRoundedCorners = DwmSetWindowAttribute(
                        Handle, DWMWA_WINDOW_CORNER_PREFERENCE,
                        ref preference, sizeof(int)) == 0;
                }
            }
            catch
            {
                nativeRoundedCorners = false;
            }

            if (nativeRoundedCorners)
                Region = null;
            else
                ApplyFallbackWindowRegion();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (!nativeRoundedCorners && Width >= 2 && Height >= 2)
                ApplyFallbackWindowRegion();

            // Fade smoothly back in when the user restores the app from the taskbar.
            if (WindowState == FormWindowState.Normal &&
                minimizedByAnimation && !closeAnimationStarted)
            {
                minimizedByAnimation = false;
                windowAnimationMode = WindowAnimationMode.Restore;
                Opacity = 0.30;
                windowAnimationTimer.Start();
            }
        }

        private void ApplyFallbackWindowRegion()
        {
            if (Width < 2 || Height < 2) return;

            Region oldRegion = Region;
            using (GraphicsPath path = AnimatedToggle.RoundedRectangle(
                new Rectangle(0, 0, Width, Height), 52))
            {
                Region = new Region(path);
            }
            if (oldRegion != null) oldRegion.Dispose();
        }

        private void StartMinimizeAnimation()
        {
            if (closeAnimationStarted || minimizePending ||
                WindowState != FormWindowState.Normal) return;

            minimizePending = true;
            windowAnimationMode = WindowAnimationMode.Minimize;
            windowAnimationTimer.Start();
        }

        private void StartCloseAnimation()
        {
            if (closeAnimationStarted || IsDisposed) return;

            closeAnimationStarted = true;
            closing = true;
            refreshTimer.Stop();
            networkToggle.Enabled = false;
            firewallToggle.Enabled = false;
            windowAnimationMode = WindowAnimationMode.Close;
            windowAnimationTimer.Start();
        }

        private void OnWindowAnimationTick(object sender, EventArgs e)
        {
            const double step = 0.12;

            if (windowAnimationMode == WindowAnimationMode.Minimize)
            {
                Opacity = Math.Max(0.38, Opacity - step);
                if (Opacity <= 0.38)
                {
                    windowAnimationTimer.Stop();
                    windowAnimationMode = WindowAnimationMode.None;
                    minimizePending = false;
                    minimizedByAnimation = true;
                    WindowState = FormWindowState.Minimized;
                    Opacity = 1.0;
                }
            }
            else if (windowAnimationMode == WindowAnimationMode.Restore)
            {
                Opacity = Math.Min(1.0, Opacity + step);
                if (Opacity >= 1.0)
                {
                    Opacity = 1.0;
                    windowAnimationTimer.Stop();
                    windowAnimationMode = WindowAnimationMode.None;
                }
            }
            else if (windowAnimationMode == WindowAnimationMode.Close)
            {
                Opacity = Math.Max(0.04, Opacity - step);
                if (Opacity <= 0.04)
                {
                    windowAnimationTimer.Stop();
                    windowAnimationMode = WindowAnimationMode.None;
                    allowClose = true;
                    Close();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.CompositingQuality = CompositingQuality.HighQuality;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Rectangle borderBounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = AnimatedToggle.RoundedRectangle(borderBounds, 48))
            using (Pen border = new Pen(Color.FromArgb(54, 72, 96), 1F))
                e.Graphics.DrawPath(border, path);
        }

        private static Label MakeLabel(string text, int x, int y, int width, int height,
            float fontSize, FontStyle style, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.SetBounds(x, y, width, height);
            label.Font = new Font("Segoe UI", fontSize, style, GraphicsUnit.Point);
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.AutoEllipsis = true;
            return label;
        }

        private void OnNetworkToggleRequested(object sender, ToggleRequestedEventArgs e)
        {
            if (Interlocked.CompareExchange(ref networkBusy, 1, 0) != 0)
            {
                networkToggle.SetValue(!e.NewValue, false);
                return;
            }

            bool requestedState = e.NewValue;
            networkToggle.Enabled = false;
            adapterStatus.Text = requestedState ? "Enabling Ethernet…" : "Disabling Ethernet…";
            adapterStatus.ForeColor = Color.FromArgb(235, 190, 100);
            internetStatus.Text = requestedState ? "Internet connectivity: reconnecting…" : "Internet connectivity: adapter turning off…";

            ThreadPool.QueueUserWorkItem(delegate
            {
                Exception failure = null;
                try { SetAdapterEnabled(requestedState); }
                catch (Exception ex) { failure = ex; }

                PostToUi(delegate
                {
                    if (failure != null)
                    {
                        networkToggle.SetValue(!requestedState, true);
                        MessageBox.Show(this, failure.Message, "Network adapter change failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    networkToggle.Enabled = true;
                    Interlocked.Exchange(ref networkBusy, 0);
                    RefreshStatuses();
                });
            });
        }

        private void OnFirewallToggleRequested(object sender, ToggleRequestedEventArgs e)
        {
            if (Interlocked.CompareExchange(ref firewallBusy, 1, 0) != 0)
            {
                firewallToggle.SetValue(!e.NewValue, false);
                return;
            }

            bool requestedState = e.NewValue;
            firewallToggle.Enabled = false;
            firewallStatus.Text = requestedState ? "Applying inbound + outbound block…" : "Removing inbound + outbound block…";
            firewallStatus.ForeColor = Color.FromArgb(235, 190, 100);

            ThreadPool.QueueUserWorkItem(delegate
            {
                Exception failure = null;
                try { SetFirewallBlocked(requestedState); }
                catch (Exception ex) { failure = ex; }

                PostToUi(delegate
                {
                    if (failure != null)
                    {
                        firewallToggle.SetValue(!requestedState, true);
                        MessageBox.Show(this, failure.Message,
                            requestedState ? "Could not block IP" : "Could not unblock IP",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    firewallToggle.Enabled = true;
                    Interlocked.Exchange(ref firewallBusy, 0);
                    RefreshStatuses();
                });
            });
        }

        private void RefreshStatuses()
        {
            if (closing || Interlocked.CompareExchange(ref refreshBusy, 1, 0) != 0) return;
            if (Volatile.Read(ref networkBusy) != 0 || Volatile.Read(ref firewallBusy) != 0)
            {
                Interlocked.Exchange(ref refreshBusy, 0);
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                StatusSnapshot snapshot = new StatusSnapshot();
                try { snapshot.AdapterEnabled = ReadAdapterEnabled(); }
                catch (Exception ex) { snapshot.AdapterError = ex.Message; }

                // A short connectivity probe runs on this worker only; it never blocks the UI.
                if (snapshot.AdapterEnabled.HasValue && snapshot.AdapterEnabled.Value)
                    snapshot.InternetConnected = CheckInternetConnection();

                try
                {
                    snapshot.InboundBlocked = IsFirewallRulePresent(InboundRuleName);
                    snapshot.OutboundBlocked = IsFirewallRulePresent(OutboundRuleName);
                }
                catch (Exception ex) { snapshot.FirewallError = ex.Message; }

                PostToUi(delegate
                {
                    ApplySnapshot(snapshot);
                    Interlocked.Exchange(ref refreshBusy, 0);
                });
            });
        }

        private void ApplySnapshot(StatusSnapshot snapshot)
        {
            if (closing || IsDisposed) return;
            if (Volatile.Read(ref networkBusy) == 0 && snapshot.AdapterEnabled.HasValue)
            {
                bool enabled = snapshot.AdapterEnabled.Value;
                networkToggle.SetValue(enabled, true);
                adapterStatus.Text = enabled ? "ETHERNET ADAPTER  •  ON" : "ETHERNET ADAPTER  •  OFF";
                adapterStatus.ForeColor = enabled ? Color.FromArgb(65, 211, 157) : Color.FromArgb(237, 116, 125);
                if (!enabled)
                {
                    internetStatus.Text = "Internet connectivity: unavailable (adapter is off)";
                    internetStatus.ForeColor = Color.FromArgb(145, 160, 182);
                }
                else if (snapshot.InternetConnected.HasValue)
                {
                    internetStatus.Text = snapshot.InternetConnected.Value
                        ? "Internet connectivity: CONNECTED"
                        : "Internet connectivity: no connection detected";
                    internetStatus.ForeColor = snapshot.InternetConnected.Value
                        ? Color.FromArgb(65, 211, 157) : Color.FromArgb(237, 173, 105);
                }
            }
            else if (Volatile.Read(ref networkBusy) == 0)
            {
                adapterStatus.Text = "ADAPTER STATUS UNAVAILABLE";
                adapterStatus.ForeColor = Color.FromArgb(237, 116, 125);
                internetStatus.Text = snapshot.AdapterError ?? "Could not read adapter status.";
            }

            if (Volatile.Read(ref firewallBusy) == 0 && snapshot.FirewallError == null)
            {
                bool inbound = snapshot.InboundBlocked;
                bool outbound = snapshot.OutboundBlocked;
                firewallToggle.SetValue(inbound || outbound, true);
                firewallDetail.Text = "Inbound: " + (inbound ? "BLOCKED" : "not blocked") +
                    "     Outbound: " + (outbound ? "BLOCKED" : "not blocked");
                if (inbound && outbound)
                {
                    firewallStatus.Text = "TEACHER IP  •  BLOCK ACTIVE";
                    firewallStatus.ForeColor = Color.FromArgb(65, 211, 157);
                }
                else if (inbound || outbound)
                {
                    firewallStatus.Text = "PARTIAL BLOCK  •  CHECK RULES";
                    firewallStatus.ForeColor = Color.FromArgb(237, 173, 105);
                }
                else
                {
                    firewallStatus.Text = "TEACHER IP  •  NOT BLOCKED";
                    firewallStatus.ForeColor = Color.FromArgb(237, 116, 125);
                }
            }
            else if (Volatile.Read(ref firewallBusy) == 0)
            {
                firewallStatus.Text = "FIREWALL STATUS UNAVAILABLE";
                firewallStatus.ForeColor = Color.FromArgb(237, 116, 125);
                firewallDetail.Text = snapshot.FirewallError;
            }
        }

        private void PostToUi(MethodInvoker action)
        {
            if (closing || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        private static bool? ReadAdapterEnabled()
        {
            using (ManagementObject adapter = FindAdapter())
            {
                if (adapter == null)
                    throw new InvalidOperationException(
                        "The network connection named '" + AdapterName +
                        "' was not found. Current Windows connection names: " +
                        GetAvailableAdapterNames());

                object value = adapter["NetEnabled"];
                if (value == null || value == DBNull.Value) return null;
                return Convert.ToBoolean(value);
            }
        }

        private static void SetAdapterEnabled(bool enabled)
        {
            // Use the Windows network-adapter WMI methods first. This avoids
            // depending on a localized netsh interface alias and fixes the
            // "The network connection does not exist" error from the old build.
            using (ManagementObject adapter = FindAdapter())
            {
                if (adapter == null)
                    throw new InvalidOperationException(
                        "Windows could not find a network connection named '" + AdapterName +
                        "'. Current connection names: " + GetAvailableAdapterNames() +
                        ". Update AdapterName near the top of InternetAndIPControl.cs to match one of these names.");

                string method = enabled ? "Enable" : "Disable";
                Exception wmiFailure = null;

                try
                {
                    object currentValue = adapter["NetEnabled"];
                    if (currentValue != null && currentValue != DBNull.Value &&
                        Convert.ToBoolean(currentValue) == enabled)
                        return;

                    object result = adapter.InvokeMethod(method, null);
                    uint returnCode = Convert.ToUInt32(result);
                    if (returnCode == 0)
                        return;

                    wmiFailure = new InvalidOperationException(
                        "Windows adapter method '" + method +
                        "' returned status code " + returnCode + ".");
                }
                catch (Exception ex)
                {
                    wmiFailure = ex;
                }

                // Fallback only if the WMI method is unavailable on this adapter.
                // Use the actual connection name read from Windows, not a hard-coded
                // localized label.
                string actualName = Convert.ToString(adapter["NetConnectionID"]);
                if (String.IsNullOrWhiteSpace(actualName))
                    actualName = AdapterName;

                try
                {
                    string quotedName = "\"" + actualName.Replace("\"", "") + "\"";
                    RunNetsh("interface set interface name=" + quotedName +
                        " admin=" + (enabled ? "enabled" : "disabled"),
                        true, "network adapter");
                }
                catch (Exception netshFailure)
                {
                    throw new InvalidOperationException(
                        "Windows could not " + (enabled ? "enable" : "disable") +
                        " the network adapter '" + actualName + "'." +
                        Environment.NewLine + Environment.NewLine +
                        "WMI: " + wmiFailure.Message +
                        Environment.NewLine + "Windows network command: " + netshFailure.Message,
                        netshFailure);
                }
            }
        }

        private static string GetAvailableAdapterNames()
        {
            try
            {
                ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT NetConnectionID FROM Win32_NetworkAdapter WHERE NetConnectionID IS NOT NULL");
                using (searcher)
                using (ManagementObjectCollection results = searcher.Get())
                {
                    System.Collections.Generic.List<string> names =
                        new System.Collections.Generic.List<string>();
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            string name = Convert.ToString(item["NetConnectionID"]);
                            if (!String.IsNullOrWhiteSpace(name)) names.Add(name);
                        }
                    }
                    return names.Count == 0 ? "(Windows returned no connection names)" :
                        String.Join(", ", names.ToArray());
                }
            }
            catch (Exception ex)
            {
                return "(could not enumerate adapters: " + ex.Message + ")";
            }
        }

        private static ManagementObject FindAdapter()
        {
            string escaped = AdapterName.Replace("\\", "\\\\").Replace("'", "\\'");
            ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "SELECT * FROM Win32_NetworkAdapter WHERE NetConnectionID = '" + escaped + "'");
            using (searcher)
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject item in results)
                {
                    // Re-open by WMI path so the object remains valid after the
                    // search collection and enumerator are disposed.
                    string objectPath = item.Path.Path;
                    item.Dispose();
                    return new ManagementObject(objectPath);
                }
            }
            return null;
        }

        private static bool CheckInternetConnection()
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult pending = client.BeginConnect("1.1.1.1", 443, null, null);
                    try
                    {
                        bool completed = pending.AsyncWaitHandle.WaitOne(1000);
                        if (!completed) return false;
                        client.EndConnect(pending);
                        return client.Connected;
                    }
                    finally
                    {
                        pending.AsyncWaitHandle.Close();
                    }
                }
            }
            catch { return false; }
        }

        private static void SetFirewallBlocked(bool block)
        {
            if (!block)
            {
                DeleteFirewallRule(InboundRuleName);
                DeleteFirewallRule(OutboundRuleName);
                return;
            }

            // Replace only rules owned by this app, then create both directions.
            DeleteFirewallRule(InboundRuleName);
            DeleteFirewallRule(OutboundRuleName);
            RunNetsh("advfirewall firewall add rule name=" + InboundRuleName +
                " dir=in action=block remoteip=" + TeacherIp + " profile=any enable=yes", true, "Windows Firewall");
            RunNetsh("advfirewall firewall add rule name=" + OutboundRuleName +
                " dir=out action=block remoteip=" + TeacherIp + " profile=any enable=yes", true, "Windows Firewall");
        }

        private static void DeleteFirewallRule(string name)
        {
            // netsh may report a no-match message when the rule is already absent; that is harmless.
            RunNetsh("advfirewall firewall delete rule name=" + name, false, "Windows Firewall");
        }

        private static bool IsFirewallRulePresent(string name)
        {
            string output = RunNetsh("advfirewall firewall show rule name=" + name + " verbose", false, "Windows Firewall");
            return output.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 &&
                   output.IndexOf(TeacherIp, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string RunNetsh(string arguments, bool requireSuccess, string operation)
        {
            string systemFolder = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string executable = Path.Combine(systemFolder, "netsh.exe");
            ProcessStartInfo start = new ProcessStartInfo();
            start.FileName = executable;
            start.Arguments = arguments;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.WindowStyle = ProcessWindowStyle.Hidden;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;

            using (Process process = new Process())
            {
                process.StartInfo = start;
                process.Start();
                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(15000))
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException("Windows Firewall command timed out.");
                }
                string result = stdout + Environment.NewLine + stderr;
                if (requireSuccess && process.ExitCode != 0)
                    throw new InvalidOperationException(
                        operation + " command failed (exit code " + process.ExitCode + "). " +
                        result.Trim());
                return result;
            }
        }

        private sealed class StatusSnapshot
        {
            public bool? AdapterEnabled;
            public bool? InternetConnected;
            public bool InboundBlocked;
            public bool OutboundBlocked;
            public string AdapterError;
            public string FirewallError;
        }
    }

    internal sealed class ToggleRequestedEventArgs : EventArgs
    {
        public bool NewValue { get; private set; }
        public ToggleRequestedEventArgs(bool value) { NewValue = value; }
    }

    internal sealed class AnimatedToggle : Control
    {
        private readonly System.Windows.Forms.Timer animationTimer;
        private float position;
        private float target;
        private bool value;
        private bool hovered;

        public event EventHandler<ToggleRequestedEventArgs> ToggleRequested;

        public AnimatedToggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(108, 52);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            animationTimer = new System.Windows.Forms.Timer();
            animationTimer.Interval = 15;
            animationTimer.Tick += OnAnimationTick;
        }

        public void SetValue(bool newValue, bool animate)
        {
            value = newValue;
            target = newValue ? 1F : 0F;
            if (!animate)
            {
                position = target;
                animationTimer.Stop();
                Invalidate();
            }
            else
            {
                animationTimer.Start();
            }
        }

        private void OnAnimationTick(object sender, EventArgs e)
        {
            float delta = target - position;
            position += delta * 0.24F;
            if (Math.Abs(delta) < 0.012F)
            {
                position = target;
                animationTimer.Stop();
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            bool next = !value;
            SetValue(next, true);
            EventHandler<ToggleRequestedEventArgs> handler = ToggleRequested;
            if (handler != null) handler(this, new ToggleRequestedEventArgs(next));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color off = Color.FromArgb(58, 73, 94);
            Color on = Color.FromArgb(22, 163, 119);
            Color track = Blend(off, on, position);
            if (!Enabled) track = Blend(track, Color.FromArgb(70, 78, 89), 0.45F);
            if (hovered && Enabled) track = Blend(track, Color.White, 0.06F);

            Rectangle trackRect = new Rectangle(2, 3, Width - 4, Height - 6);
            using (GraphicsPath path = RoundedRectangle(trackRect, trackRect.Height))
            using (SolidBrush brush = new SolidBrush(track))
                g.FillPath(brush, path);

            string word = position >= 0.5F ? "ON" : "OFF";
            using (Font font = new Font("Segoe UI", 8.5F, FontStyle.Bold))
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(242, 248, 252)))
            {
                Rectangle textRect = position >= 0.5F
                    ? new Rectangle(8, 3, 40, Height - 6)
                    : new Rectangle(Width - 48, 3, 40, Height - 6);
                StringFormat format = new StringFormat();
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(word, font, textBrush, textRect, format);
                format.Dispose();
            }

            int diameter = Height - 16;
            int x = 8 + (int)((Width - diameter - 16) * position);
            Rectangle knob = new Rectangle(x, 8, diameter, diameter);
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(45, 0, 0, 0)))
                g.FillEllipse(shadow, knob.X + 1, knob.Y + 2, knob.Width, knob.Height);
            using (SolidBrush knobBrush = new SolidBrush(Color.FromArgb(248, 251, 255)))
                g.FillEllipse(knobBrush, knob);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animationTimer.Dispose();
            base.Dispose(disposing);
        }

        private static Color Blend(Color a, Color b, float amount)
        {
            amount = Math.Max(0F, Math.Min(1F, amount));
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * amount),
                (int)(a.G + (b.G - a.G) * amount),
                (int)(a.B + (b.B - a.B) * amount));
        }

        internal static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return path;

            int d = Math.Max(1, Math.Min(radius,
                Math.Min(bounds.Width, bounds.Height)));
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class RoundedPanel : Panel
    {
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }

        public RoundedPanel()
        {
            FillColor = Color.FromArgb(20, 30, 46);
            BorderColor = Color.FromArgb(39, 55, 76);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Color.FromArgb(10, 16, 28) : Parent.BackColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.CompositingQuality = CompositingQuality.HighQuality;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = AnimatedToggle.RoundedRectangle(bounds, 40))
            using (SolidBrush fill = new SolidBrush(FillColor))
            using (Pen border = new Pen(BorderColor, 1F))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
            base.OnPaint(e);
        }
    }

    internal sealed class SoftButton : Control
    {
        private bool hovered;
        private bool pressed;
        private float hoverAmount;
        private float pressAmount;
        private readonly System.Windows.Forms.Timer visualTimer;

        public Color BaseColor { get; set; }
        public Color HoverColor { get; set; }

        public SoftButton(string text)
        {
            Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            ForeColor = Color.White;
            Cursor = Cursors.Hand;
            BaseColor = Color.FromArgb(49, 104, 157);
            HoverColor = Color.FromArgb(62, 126, 186);
            BackColor = Color.Transparent;

            visualTimer = new System.Windows.Forms.Timer();
            visualTimer.Interval = 15;
            visualTimer.Tick += delegate
            {
                float hoverTarget = hovered ? 1F : 0F;
                float pressTarget = pressed ? 1F : 0F;
                hoverAmount += (hoverTarget - hoverAmount) * 0.26F;
                pressAmount += (pressTarget - pressAmount) * 0.32F;

                if (Math.Abs(hoverTarget - hoverAmount) < 0.015F &&
                    Math.Abs(pressTarget - pressAmount) < 0.015F)
                {
                    hoverAmount = hoverTarget;
                    pressAmount = pressTarget;
                    visualTimer.Stop();
                }
                Invalidate();
            };
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            visualTimer.Start();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            pressed = false;
            visualTimer.Start();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                visualTimer.Start();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            visualTimer.Start();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color fill = Blend(BaseColor, HoverColor, hoverAmount);
            if (pressed) fill = Blend(fill, Color.Black, 0.10F);
            if (!Enabled) fill = Blend(fill, Color.FromArgb(65, 76, 91), 0.55F);

            int inset = (int)Math.Round(pressAmount * 1.2F);
            Rectangle rect = new Rectangle(inset, inset,
                Math.Max(1, Width - 1 - inset * 2),
                Math.Max(1, Height - 1 - inset * 2));

            using (GraphicsPath path = AnimatedToggle.RoundedRectangle(
                rect, Math.Min(18, rect.Height)))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen border = new Pen(Blend(fill, Color.White, 0.12F), 1F))
            using (StringFormat format = new StringFormat())
            using (SolidBrush textBrush = new SolidBrush(
                Enabled ? ForeColor : Color.FromArgb(155, 165, 178)))
            {
                g.FillPath(brush, path);
                g.DrawPath(border, path);
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(Text, Font, textBrush, rect, format);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) visualTimer.Dispose();
            base.Dispose(disposing);
        }

        private static Color Blend(Color a, Color b, float amount)
        {
            amount = Math.Max(0F, Math.Min(1F, amount));
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * amount),
                (int)(a.G + (b.G - a.G) * amount),
                (int)(a.B + (b.B - a.B) * amount));
        }
    }
}
