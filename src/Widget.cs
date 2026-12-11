using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Clockwork
{
    internal sealed class Widget : Window
    {
        private readonly Preferences prefs;
        private readonly bool interactive;
        internal readonly InstrumentFace Instrument;
        internal Grid Face
        {
            get
            {
                return Instrument.Root;
            }
        }

        internal Style FlatButton
        {
            get
            {
                return (Style)Face.FindResource("FlatButton");
            }
        }

        private readonly DispatcherTimer clock = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private Forms.NotifyIcon tray;
        private System.Drawing.Icon trayImage;
        private Reading reading;
        private UsageProblem problem;
        private bool checking, closing, settingsFailed;
        private int failures;
        private DateTimeOffset nextCheck, lastAttempt;
        private DateTimeOffset? previewTime;
        private Point? dragStart;
        private Gallery gallery;
        private PaceWindow paceWindow;
        private bool fableSchedule;
        internal Widget(Preferences preferences, bool interactive)
        {
            prefs = preferences;
            this.interactive = interactive;
            Title = "Steam Punk Usage Gauges";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = true;
            using (var s = Assets.Open("meter.ico"))
                Icon = new IconBitmapDecoder(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Last();
            Instrument = new InstrumentFace(interactive);
            Content = new Viewbox
            {
                Stretch = Stretch.Uniform,
                Child = Face
            };
            OptionsForSize(prefs.Size);
            SetSkin(Skin.Find(prefs.Theme));
            SetPin();
            Instrument.Options.Click += delegate
            {
                Menu(Instrument.Options);
            };
            Instrument.Refresh.Click += delegate
            {
                RefreshUsage(true);
            };
            Instrument.AllPeg.Click += delegate { ShowPace(false); };
            Instrument.FablePeg.Click += delegate { ShowPace(true); };
            PreviewMouseLeftButtonDown += BeginDrag;
            PreviewMouseMove += MoveDrag;
            PreviewMouseLeftButtonUp += delegate
            {
                dragStart = null;
            };
            MouseRightButtonUp += delegate (object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Menu(null);
            };
            PreviewKeyDown += OnKey;
            if (!interactive)
                return;
            SourceInitialized += delegate
            {
                Desktop.Place(this, prefs);
            };
            Loaded += delegate
            {
                Desktop.Clamp(this);
                InstallTray();
                SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
                SystemEvents.PowerModeChanged += OnPower;
                clock.Tick += Tick;
                clock.Start();
                RefreshUsage(false);
            };
            Closing += Shutdown;
        }

        private void BeginDrag(object sender, MouseButtonEventArgs e)
        {
            dragStart = null;
            if (e.ChangedButton != MouseButton.Left)
                return;
            DependencyObject node = e.OriginalSource as DependencyObject;
            while (node != null && node != Face)
            {
                if (node is ButtonBase)
                    return;
                var content = node as FrameworkContentElement;
                node = content != null ? content.Parent : VisualTreeHelper.GetParent(node);
            }

            dragStart = e.GetPosition(this);
        }

        private void MoveDrag(object sender, MouseEventArgs e)
        {
            if (!dragStart.HasValue || e.LeftButton != MouseButtonState.Pressed)
                return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - dragStart.Value.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - dragStart.Value.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;
            dragStart = null;
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                return;
            }

            Persist();
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!closing)
                    Desktop.Clamp(this);
            }));
        }

        private void OnPower(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!closing)
                        Tick(this, EventArgs.Empty);
                }));
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5)
            {
                RefreshUsage(true);
                e.Handled = true;
            }

            if (e.Key == Key.Apps || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
            {
                Menu(null);
                e.Handled = true;
            }

            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;
            int i = (int)e.Key - (int)Key.D1;
            if (i >= 0 && i < Skin.AllSkins.Length)
            {
                ChooseSkin(Skin.AllSkins[i]);
                e.Handled = true;
            }

            if (e.Key == Key.P)
            {
                TogglePin();
                e.Handled = true;
            }

            if (e.Key == Key.T)
            {
                OpenPace();
                e.Handled = true;
            }
        }

        private void SetPin()
        {
            Topmost = prefs.Pinned;
            if (gallery != null)
                gallery.Topmost = prefs.Pinned;
            if (paceWindow != null)
                paceWindow.Topmost = prefs.Pinned;
        }

        internal void TogglePin()
        {
            prefs.Pinned = !prefs.Pinned;
            SetPin();
            Persist();
        }

        private void SetSkin(Skin skin)
        {
            skin.Apply(Resources);
            Instrument.SetSkin(skin);
            if (paceWindow != null)
                skin.Apply(paceWindow.Resources);
            RenderReadout();
        }

        internal void ChooseSkin(Skin skin)
        {
            prefs.Theme = skin.Id;
            SetSkin(skin);
            Persist();
        }

        internal void OptionsForSize(int size)
        {
            prefs.Size = Array.IndexOf(Preferences.Sizes, size) >= 0 ? size : 100;
            Width = Face.Width * prefs.Size / 100.0;
            Height = Face.Height * prefs.Size / 100.0;
        }

        private void Persist()
        {
            if (!interactive || !IsLoaded)
                return;
            Desktop.Remember(this, prefs);
            settingsFailed = !prefs.Save();
            if (settingsFailed)
                RenderReadout();
        }

        internal InstrumentFace Preview(Skin skin)
        {
            var face = new InstrumentFace(false);
            face.SetSkin(skin);
            var now = previewTime ?? DateTimeOffset.UtcNow;
            face.SetReading(reading, new PaceTargets(reading, now, TimeZoneInfo.Local, prefs.SaturdayGoal), now);
            return face;
        }

        internal void OpenGallery()
        {
            if (gallery != null)
            {
                gallery.Activate();
                return;
            }

            gallery = new Gallery(this, Instrument.Skin, ChooseSkin);
            gallery.Closed += delegate
            {
                gallery = null;
            };
            gallery.Show();
        }

        internal void OpenPace()
        {
            ShowPace(reading != null && (reading.All == null || !reading.All.Reset.HasValue) &&
                reading.Fable != null && reading.Fable.Reset.HasValue);
        }

        private void ShowPace(bool fable)
        {
            fableSchedule = fable;
            if (paceWindow != null)
            {
                RenderReadout();
                paceWindow.Activate();
                return;
            }

            paceWindow = new PaceWindow(this, Instrument.Skin);
            paceWindow.Closed += delegate
            {
                paceWindow = null;
            };
            RenderReadout();
            paceWindow.Show();
        }

        private void InstallTray()
        {
            using (var s = Assets.Open("meter.ico"))
            using (var icon = new System.Drawing.Icon(s, 32, 32))
                trayImage = (System.Drawing.Icon)icon.Clone();
            tray = new Forms.NotifyIcon
            {
                Icon = trayImage,
                Text = "Steam Punk Usage Gauges",
                Visible = true
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show instrument", null, delegate
            {
                Reveal();
            });
            menu.Items.Add("Weekly pace…", null, delegate
            {
                Reveal();
                OpenPace();
            });
            menu.Items.Add("Appearance…", null, delegate
            {
                Reveal();
                OpenGallery();
            });
            menu.Items.Add("Exit", null, delegate
            {
                Close();
            });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate (object s, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left)
                    Reveal();
            };
        }

        internal void Reveal()
        {
            if (!IsVisible)
                Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        }

        private MenuItem Item(string title, Action click = null, bool? check = null)
        {
            var item = new MenuItem
            {
                Header = title,
                Style = (Style)Face.FindResource("InstrumentItem")
            };
            if (check.HasValue)
            {
                item.IsCheckable = true;
                item.IsChecked = check.Value;
            }

            if (click != null)
                item.Click += delegate
                {
                    click();
                };
            return item;
        }

        internal ContextMenu CreateMenu(FrameworkElement anchor)
        {
            var menu = new ContextMenu
            {
                PlacementTarget = anchor ?? Face,
                Placement = anchor == null ? PlacementMode.MousePoint : PlacementMode.Bottom,
                Style = (Style)Face.FindResource("InstrumentMenu")
            };
            Instrument.Skin.Apply(menu.Resources);
            menu.Items.Add(Item("Weekly pace…", OpenPace));
            menu.Items.Add(Item("Appearance…", OpenGallery));
            var sizes = Item("Instrument size");
            foreach (int value in Preferences.Sizes)
            {
                int size = value;
                sizes.Items.Add(Item(size + "%", delegate
                {
                    OptionsForSize(size);
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                    {
                        Desktop.Clamp(this);
                        Persist();
                    }));
                }, prefs.Size == size));
            }

            menu.Items.Add(sizes);
            menu.Items.Add(Item("Always on top", TogglePin, prefs.Pinned));
            var goals = Item("Pace schedule");
            goals.Items.Add(Item("Use each allowance’s reset", delegate { ChooseSchedule(false); }, !prefs.SaturdayGoal));
            goals.Items.Add(Item("Saturday at 7 PM (local)", delegate { ChooseSchedule(true); }, prefs.SaturdayGoal));
            menu.Items.Add(goals);
            var refresh = Item("Refresh usage", delegate
            {
                RefreshUsage(true);
            });
            refresh.IsEnabled = CanRefresh();
            menu.Items.Add(refresh);
            menu.Items.Add(Item("Open Claude usage page", OpenUsagePage));
            menu.Items.Add(Item("Hide to notification area", delegate
            {
                Persist();
                if (gallery != null)
                    gallery.Close();
                if (paceWindow != null)
                    paceWindow.Close();
                Hide();
            }));
            menu.Items.Add(Item("Exit", Close));
            return menu;
        }

        private void Menu(FrameworkElement anchor)
        {
            CreateMenu(anchor).IsOpen = true;
        }

        internal void ChooseSchedule(bool saturdayGoal)
        {
            prefs.SaturdayGoal = saturdayGoal;
            RenderReadout();
            Persist();
        }

        private void OpenUsagePage()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://claude.ai/settings/usage") { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                MessageBox.Show(this, "Open https://claude.ai/settings/usage in your browser.", "Claude usage", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private bool CanRefresh()
        {
            return !checking && DateTimeOffset.UtcNow - lastAttempt >= TimeSpan.FromSeconds(30);
        }

        private void Tick(object sender, EventArgs e)
        {
            RenderReadout();
            if (!checking && DateTimeOffset.UtcNow >= nextCheck)
                RefreshUsage(false);
        }

        private async void RefreshUsage(bool manual)
        {
            if (!interactive || closing || checking || (manual && !CanRefresh()))
                return;
            checking = true;
            lastAttempt = DateTimeOffset.UtcNow;
            RenderReadout();
            try
            {
                var result = await Task.Run(() => ClaudeUsage.Read(lifetime.Token));
                if (closing)
                    return;
                reading = result;
                problem = null;
                failures = 0;
            }
            catch (OperationCanceledException)
            {
                if (closing)
                    return;
            }
            catch (Exception e)
            {
                if (closing)
                    return;
                problem = e as UsageProblem ?? new UsageProblem("Couldn’t refresh", "The local Claude Code process could not complete its usage check. Open Claude Code and retry.");
                if (problem.ClearReading)
                    reading = null;
                failures = Math.Min(failures + 1, 4);
            }
            finally
            {
                checking = false;
                if (!closing)
                {
                    nextCheck = DateTimeOffset.UtcNow.AddMinutes(failures <= 1 ? 5 : Math.Min(30, 5 * (1 << (failures - 1))));
                    RenderReadout();
                }
            }
        }

        private static string Stamp(DateTimeOffset at)
        {
            var local = at.ToLocalTime();
            return (local.Date == DateTime.Now.Date ? "" : local.ToString("ddd", CultureInfo.CurrentCulture) + " ") + local.ToString("t", CultureInfo.CurrentCulture);
        }

        internal void ShowSample(Reading sample, DateTimeOffset? at = null)
        {
            reading = sample;
            previewTime = at;
            RenderReadout();
        }

        private void RenderReadout()
        {
            var now = previewTime ?? DateTimeOffset.UtcNow;
            var pace = new PaceTargets(reading, now, TimeZoneInfo.Local, prefs.SaturdayGoal);
            Instrument.SetReading(reading, pace, now);
            bool old = reading != null && (reading.Cached || (now - reading.AsOf).TotalMinutes > 12);
            bool expired = reading != null && ((reading.All != null && reading.All.Expired(now)) || (reading.Fable != null && reading.Fable.Expired(now)));
            string status, detail;
            var lamp = Color.FromRgb(91, 197, 134);
            if (!interactive)
            {
                status = "Sample readings";
                detail = "Instrument preview";
            }
            else if (checking)
            {
                status = "Checking Claude Code…";
                detail = "Reading both weekly allowances.";
                lamp = Color.FromRgb(104, 172, 202);
            }
            else if (problem != null || old || expired)
            {
                lamp = Color.FromRgb(236, 165, 72);
                status = reading != null ? "Last reading " + Stamp(reading.AsOf) : problem != null ? problem.Message : "Awaiting usage";
                detail = (problem != null ? problem.Detail : expired ? "Waiting for the new weekly window." : "Claude Code returned a cached reading.") + "\nNext check " + Stamp(nextCheck);
            }
            else if (reading != null)
            {
                status = "Checked " + Stamp(reading.AsOf);
                detail = "Claude Code refreshes every five minutes.";
            }
            else
            {
                status = "Connecting…";
                detail = "Looking for the signed-in Claude Code account.";
            }

            if (settingsFailed)
            {
                status = "Settings couldn’t save";
                detail += "\nWindows could not save the display preferences.";
                lamp = Colors.Orange;
            }

            Instrument.SetStatus(status, detail, lamp, !interactive || CanRefresh());
            if (paceWindow != null)
                paceWindow.Update(pace, reading, now, status, fableSchedule);
            if (tray != null)
            {
                string all = Instrument.All.Used.HasValue ? reading.All.UsedText + "%" : "—";
                string fable = Instrument.Fable.Used.HasValue ? reading.Fable.UsedText + "%" : "—";
                string summary = "Used · All " + all + " · Fable " + fable +
                    (pace.All == null ? "" : " · All target " + WeeklyPace.Percent(pace.All.Used, "0.0")) +
                    (old || expired || problem != null ? " · Cached" : "");
                tray.Text = summary.Length <= 63 ? summary : summary.Substring(0, 62) + "…";
            }
        }

        private void Shutdown(object sender, CancelEventArgs e)
        {
            closing = true;
            clock.Stop();
            lifetime.Cancel();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.PowerModeChanged -= OnPower;
            Persist();
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Dispose();
            }

            if (trayImage != null)
                trayImage.Dispose();
        }
    }
}
