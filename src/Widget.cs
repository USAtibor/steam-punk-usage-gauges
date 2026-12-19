using System;
using System.ComponentModel;
using System.Collections.Generic;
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
        private Forms.NotifyIcon tray;
        private System.Drawing.Icon trayImage;
        private readonly Dictionary<string, UsageSource> sources = new Dictionary<string, UsageSource>();
        private readonly Dictionary<string, CancellationTokenSource> lifetimes = new Dictionary<string, CancellationTokenSource>();
        private GaugeSpec[] active;
        internal GaugeSpec[] Active { get { return active; } }
        internal int ActiveSources { get { return sources.Count; } }
        private bool closing, settingsFailed;
        private DateTimeOffset? previewTime;
        private Point? dragStart;
        private Gallery gallery;
        private PaceWindow paceWindow;
        private string selectedDial;
        internal PocketWatch Watch { get; private set; }
        private System.Drawing.Rectangle expandedBounds, expandedArea;
        private void RemoveSource(string id)
        {
            if (!sources.Remove(id)) return;
            lifetimes[id].Cancel();
            lifetimes[id].Dispose();
            lifetimes.Remove(id);
        }

        private void SyncSources(bool edited)
        {
            active = prefs.Layout.Visible(prefs.Compact);
            foreach (string id in sources.Keys.ToArray())
                if (!active.Any(g => g.SourceId == id) || (edited && id.StartsWith("local-"))) RemoveSource(id);
            foreach (var spec in active)
            {
                if (sources.ContainsKey(spec.SourceId)) continue;
                sources.Add(spec.SourceId, spec.CreateSource(prefs, DateTimeOffset.UtcNow));
                lifetimes.Add(spec.SourceId, new CancellationTokenSource());
            }
            if (!active.Any(g => g.Id == selectedDial)) selectedDial = active[0].Id;
        }

        internal GaugeView[] Views(DateTimeOffset now)
        {
            return active.Select(g => new GaugeView(g, sources[g.SourceId], now, prefs.SaturdayGoal)).ToArray();
        }

        internal Widget(Preferences preferences, bool interactive)
        {
            prefs = preferences;
            this.interactive = interactive;
            prefs.Layout = GaugePlan.Normalize(prefs.Layout);
            SyncSources(false);
            Title = "Steam Punk Usage Gauges · V4.2";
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
            Instrument.Fold.Click += delegate { Fold(); };
            Instrument.Options.Click += delegate
            {
                Menu(Instrument.Options);
            };
            Instrument.Refresh.Click += delegate
            {
                RefreshUsage(true);
            };
            Instrument.Selected += delegate(string id) {
                if (id == "gemini" && interactive && sources[id].Manual && sources[id].Latest == null) ConfigureGemini();
                else if (id == "grok" && interactive && sources[id].Latest == null && !sources[id].Checking) ConfigureGrok();
                else ShowPace(id);
            };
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
            Closing += Shutdown;
            if (!interactive)
                return;
            SourceInitialized += delegate
            {
                Desktop.Place(this, prefs);
            };
            Loaded += delegate
            {
                if (tray != null) return;
                Desktop.Clamp(this);
                InstallTray();
                SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
                SystemEvents.PowerModeChanged += OnPower;
                clock.Tick += Tick;
                clock.Start();
                RefreshUsage(false);
            };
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
                if (closing) return;
                if (Watch != null) Desktop.DockWatch(Watch);
                else Desktop.Clamp(this);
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

            if (e.Key == Key.M)
            {
                ManageServices();
                e.Handled = true;
            }

            if (e.Key == Key.W)
            {
                e.Handled = true;
                Fold();
            }

            if (e.Key == Key.D)
            {
                ToggleCompact();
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
            Instrument.SetSkin(skin, active, prefs.Layout.Columns(prefs.Compact));
            OptionsForSize(prefs.Size);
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
            double scale = prefs.Size / 100.0;
            if (interactive)
            {
                var area = SystemParameters.WorkArea;
                scale = Math.Min(scale, Math.Min((area.Width - 12) / Face.Width, (area.Height - 12) / Face.Height));
            }
            Width = Face.Width * scale;
            Height = Face.Height * scale;
        }

        private void Persist()
        {
            if (!interactive || !IsLoaded)
                return;
            if (Watch == null && IsVisible) Desktop.Remember(this, prefs);
            settingsFailed = !prefs.Save();
            if (settingsFailed)
                RenderReadout();
        }

        internal InstrumentFace Preview(Skin skin)
        {
            return Preview(skin, prefs.Layout, prefs.Compact);
        }

        internal InstrumentFace Preview(Skin skin, GaugePlan layout, bool compact)
        {
            var face = new InstrumentFace(false);
            var specs = layout.Visible(compact);
            var now = previewTime ?? DateTimeOffset.UtcNow;
            face.SetSkin(skin, specs, layout.Columns(compact));
            var data = specs.Select(g => {
                UsageSource source;
                sources.TryGetValue(g.SourceId, out source);
                if (g.Custom && !g.FileBased) source = g.CreateSource(prefs, now);
                if (g.FileBased && !active.Any(a => a.Id == g.Id && a.FileName == g.FileName)) source = null;
                return new GaugeView(g, source, now, prefs.SaturdayGoal);
            }).ToArray();
            face.SetReading(data, now, interactive);
            return face;
        }

        internal void ManageServices()
        {
            var panel = new ServicesWindow(this, Instrument.Skin, prefs.Layout, prefs.Compact, prefs.GeminiAuto);
            if (panel.ShowDialog() == true) ApplyLayout(panel.Plan, panel.Compact);
        }

        internal void ApplyLayout(GaugePlan plan, bool compact)
        {
            if (paceWindow != null) paceWindow.Close();
            if (gallery != null) gallery.Close();
            bool edited = plan != prefs.Layout;
            prefs.Layout = GaugePlan.Normalize(plan);
            prefs.Compact = compact;
            SyncSources(edited);
            SetSkin(Instrument.Skin);
            if (!interactive) return;
            RefreshUsage(false);
            Persist();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { Desktop.Clamp(this); Persist(); }));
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
            ShowPace(sources.ContainsKey("codex") ? "codex" : active[0].Id);
        }

        internal void ShowPace(string dial)
        {
            selectedDial = dial;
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
                Text = "Steam Punk Usage Gauges · V4.2",
                Visible = true
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show instrument", null, delegate
            {
                Reveal();
            });
            menu.Items.Add("Manage services...", null, delegate { Reveal(); ManageServices(); });
            menu.Items.Add("Usage and resets…", null, delegate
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

        private bool AnimateWatch { get { return interactive && SystemParameters.ClientAreaAnimation; } }

        private Point ClaspPivot()
        {
            var button = Instrument.Fold;
            return new Point((Canvas.GetLeft(button) + button.Width / 2) / Face.Width,
                             (Canvas.GetTop(button) + button.Height / 2) / Face.Height);
        }

        internal void Fold()
        {
            if (closing || Watch != null || !IsVisible || WindowState != WindowState.Normal) return;
            if (paceWindow != null) paceWindow.Close();
            if (gallery != null) gallery.Close();
            dragStart = null;
            Persist();
            expandedBounds = Desktop.Bounds(this);
            expandedArea = Forms.Screen.FromRectangle(expandedBounds).WorkingArea;

            var watch = new PocketWatch((Style)Face.FindResource("HardwareButton"), interactive) { Icon = Icon };
            var menu = new ContextMenu { Style = (Style)Face.FindResource("InstrumentMenu") };
            Instrument.Skin.Apply(menu.Resources);
            menu.Items.Add(Item("Restore gauges", Reveal));
            menu.Items.Add(Item("Watch sound", ToggleWatchSound, prefs.WatchSound));
            menu.Items.Add(Item("Exit", Close));
            watch.Lid.ContextMenu = menu;
            watch.Closed += delegate
            {
                Watch = null;
                if (closing) return;
                var surface = (FrameworkElement)Content;
                surface.IsHitTestVisible = true;
                surface.RenderTransform = Transform.Identity;
                surface.BeginAnimation(OpacityProperty, null);
                if (!IsVisible) Show();
                Desktop.Restore(this, expandedBounds, expandedArea);
                if (interactive)
                {
                    Activate();
                    if (Keyboard.Modifiers == ModifierKeys.Control) Instrument.Fold.Focus();
                    if (prefs.WatchSound) PocketWatch.PlayClick();
                }
                if (AnimateWatch) PocketWatch.Transition(surface, ClaspPivot(), true, null);
            };
            Watch = watch;
            var now = previewTime ?? DateTimeOffset.UtcNow;
            watch.UpdateReadings(Views(now), now);
            watch.Show();
            if (interactive && Keyboard.Modifiers == ModifierKeys.Control) watch.Activate();
            if (interactive && prefs.WatchSound) PocketWatch.PlayClick();

            if (!AnimateWatch)
            {
                Hide();
                return;
            }
            var dashboard = (FrameworkElement)Content;
            dashboard.IsHitTestVisible = false;
            PocketWatch.Transition(watch.Lid, new Point(.5, .65), true, null);
            PocketWatch.Transition(dashboard, ClaspPivot(), false, delegate
            {
                if (!closing && Watch == watch) Hide();
            });
        }

        private void ToggleWatchSound()
        {
            prefs.WatchSound = !prefs.WatchSound;
            if (interactive && prefs.WatchSound) PocketWatch.PlayClick();
            Persist();
        }

        internal void Reveal()
        {
            if (closing) return;
            if (Watch != null)
            {
                Watch.Close();
                return;
            }
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (interactive) Activate();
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
            menu.Items.Add(Item("Manage services...  (Ctrl+M)", ManageServices));
            menu.Items.Add(Item("Usage and resets…", OpenPace));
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
            menu.Items.Add(Item("Compact layout (Ctrl+D)", ToggleCompact, prefs.Compact));
            menu.Items.Add(Item("Fold to pocket watch (Ctrl+W)", Fold));
            menu.Items.Add(Item("Watch sound", ToggleWatchSound, prefs.WatchSound));
            var goals = Item("Claude pace schedule");
            goals.Items.Add(Item("Use each allowance’s reset", delegate { ChooseSchedule(false); }, !prefs.SaturdayGoal));
            goals.Items.Add(Item("Saturday at 7 PM (local)", delegate { ChooseSchedule(true); }, prefs.SaturdayGoal));
            menu.Items.Add(goals);
            var refresh = Item("Refresh usage", delegate
            {
                RefreshUsage(true);
            });
            refresh.IsEnabled = CanRefresh();
            menu.Items.Add(refresh);
            menu.Items.Add(Item("Open Claude usage page", delegate { OpenUsagePage("https://claude.ai/settings/usage"); }));
            menu.Items.Add(Item("Open Codex usage page", OpenCodexUsage));
            menu.Items.Add(Item("Gemini in Antigravity...", ConfigureGemini));
            menu.Items.Add(Item("Grok weekly limit...", ConfigureGrok));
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

        internal void ConfigureGemini()
        {
            var form = new GeminiWindow(this, Instrument.Skin, prefs.Gemini, prefs.GeminiAuto);
            if (form.ShowDialog() != true) return;
            if (form.Automatic && prefs.GeminiAuto) return;
            RemoveSource("gemini");
            prefs.Gemini = form.Result;
            prefs.GeminiAuto = form.Automatic;
            SyncSources(false);
            Persist();
            RefreshUsage(false);
            RenderReadout();
        }

        private void ConfigureGrok()
        {
            var form = new GrokWindow(this, Instrument.Skin, prefs.Grok);
            if (form.ShowDialog() != true) return;
            RemoveSource("grok");
            prefs.Grok = form.Result;
            SyncSources(false);
            Persist();
            RefreshUsage(false);
        }

        internal void OpenCodexUsage()
        {
            OpenUsagePage("https://chatgpt.com/settings/usage");
        }

        private void OpenUsagePage(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                MessageBox.Show(this, "Open " + url + " in your browser.", "Account usage", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private bool CanRefresh()
        {
            var now = DateTimeOffset.UtcNow;
            return sources.Values.Any(s => s.Ready(now, true));
        }

        private void Tick(object sender, EventArgs e)
        {
            if (Watch != null) Desktop.DockWatch(Watch);
            RefreshUsage(false);
        }

        private void RefreshUsage(bool manual)
        {
            if (!interactive || closing) return;
            var now = DateTimeOffset.UtcNow;
            foreach (var entry in sources)
                if (entry.Value.Ready(now, manual))
                    UpdateSource(entry.Value, lifetimes[entry.Key].Token);
            RenderReadout();
        }

        private async void UpdateSource(UsageSource source, CancellationToken token)
        {
            await source.Refresh(token);
            if (!closing && !token.IsCancellationRequested) RenderReadout();
        }

        internal void ShowSample(Reading sample, DateTimeOffset? at = null, Reading codexSample = null, Reading geminiSample = null, Reading grokSample = null)
        {
            if (interactive) throw new InvalidOperationException("Sample data belongs to previews only.");
            if (sources.ContainsKey("claude")) sources["claude"].Sample(sample);
            if (sources.ContainsKey("codex")) sources["codex"].Sample(codexSample);
            if (sources.ContainsKey("gemini")) sources["gemini"].Sample(geminiSample);
            if (sources.ContainsKey("grok")) sources["grok"].Sample(grokSample);
            previewTime = at;
            RenderReadout();
        }

        internal void ToggleCompact() { ApplyLayout(prefs.Layout, !prefs.Compact); }

        private void RenderReadout()
        {
            var now = previewTime ?? DateTimeOffset.UtcNow;
            if (interactive && prefs.Grok != null && prefs.Grok.ReadingAt(now) == null)
            {
                prefs.Grok = null;
                if (sources.ContainsKey("grok") && sources["grok"].Saved) sources["grok"].Sample(null);
                if (IsLoaded) Persist();
            }
            if (interactive && !prefs.GeminiAuto && prefs.Gemini != null && prefs.Gemini.ReadingAt(now) == null)
            {
                prefs.Gemini = null;
                if (sources.ContainsKey("gemini")) sources["gemini"].Sample(null);
                if (IsLoaded) Persist();
            }
            var views = Views(now);
            Instrument.SetReading(views, now, interactive);
            if (interactive && sources.ContainsKey("gemini") && sources["gemini"].Manual && sources["gemini"].Latest == null)
            {
                const string help = "Set up Gemini usage in Antigravity";
                Instrument["gemini"].Plate.ToolTip = help;
                AutomationProperties.SetName(Instrument["gemini"].Plate, help);
            }
            if (interactive && sources.ContainsKey("grok") && sources["grok"].Latest == null && !sources["grok"].Checking)
            {
                const string help = "Enter the Grok Weekly Premium Limit from Settings > Usage";
                Instrument["grok"].Plate.ToolTip = help;
                AutomationProperties.SetName(Instrument["grok"].Plate, help);
            }
            var connections = views.Select(g => g.Source).Distinct().ToArray();
            bool checking = connections.Any(s => s.Checking);
            bool stale = interactive && connections.Any(s => s.Stale(now));
            string status = interactive ? string.Join("     ", connections.Select(s => s.Status(now))) : "Sample readings";
            string detail = interactive ? string.Join("\n", connections.Select(s => s.Detail(now))) : "Instrument preview";
            var lamp = checking ? Color.FromRgb(104, 172, 202) :
                stale || settingsFailed ? Color.FromRgb(236, 165, 72) : Color.FromRgb(91, 197, 134);
            if (settingsFailed) detail += "\nWindows could not save the display preferences.";
            Instrument.SetStatus(interactive ? "Usage and resets" : status, detail, lamp, !interactive || CanRefresh());
            if (Watch != null) Watch.UpdateReadings(views, now);
            if (paceWindow != null) paceWindow.Update(views, now, status, detail, selectedDial);
            if (tray != null)
            {
                string summary = string.Join("  ", views.Select(v => v.Spec.Name + " " + Display.Percent(v.Quota, now)));
                if (sources.ContainsKey("codex"))
                {
                    var count = Display.ResetCount(sources["codex"].Latest, now);
                    summary += "  R" + (count.HasValue ? count.Value.ToString() : "-");
                }
                if (stale) summary = "* " + summary;
                tray.Text = summary.Length <= 63 ? summary : summary.Substring(0, 62) + ".";
            }
        }

        private void Shutdown(object sender, CancelEventArgs e)
        {
            closing = true;
            if (Watch != null) Watch.Close();
            clock.Stop();
            foreach (string key in sources.Keys.ToArray()) RemoveSource(key);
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
