using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Clockwork
{
    public sealed class Preferences
    {
        public string Theme { get; set; }
        public int Size { get; set; }
        public bool Pinned { get; set; }
        public bool SaturdayGoal { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }
        public bool Compact { get; set; }
        public bool WatchSound { get; set; }
        public GaugePlan Layout { get; set; }
        public bool GeminiAuto { get; set; }
        public GeminiSnapshot Gemini { get; set; }
        public GrokSnapshot Grok { get; set; }
        public Preferences() { Theme = "deco"; Size = 100; Pinned = true; Layout = GaugePlan.Default(); }

        // A portable copy keeps its choices beside the executable. Installed copies can use AppData.
        private static string Portable { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GaugesConceptV4.settings.json"); } }
        private static string PerUser { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamPunkUsageGauges", "ConceptV4.settings.json"); } }
        private static string path;
        internal static readonly int[] Sizes = { 80, 100, 125, 150 };
        internal static Preferences Load()
        {
            foreach (var file in new[] { Portable, PerUser }.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc))
            {
                try
                {
                    var serializer = new JavaScriptSerializer();
                    var fields = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                    if (fields == null) continue;
                    var result = serializer.ConvertToType<Preferences>(fields);
                    result.Layout = GaugePlan.Normalize(result.Layout);
                    result.Theme = Skin.Find(result.Theme).Id;
                    if (Array.IndexOf(Sizes, result.Size) < 0) result.Size = 100;
                    path = file;
                    return result;
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException)) throw; }
            }
            return new Preferences();
        }

        internal bool Save()
        {
            var json = new JavaScriptSerializer().Serialize(this);
            foreach (var file in path == PerUser ? new[] { PerUser } : new[] { Portable, PerUser })
            {
                var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllText(temp, json);
                    if (File.Exists(file)) File.Replace(temp, file, null);
                    else File.Move(temp, file);
                    path = file;
                    return true;
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
                finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
            return false;
        }
    }

    internal static class Desktop
    {
        [StructLayout(LayoutKind.Sequential)] private struct RectI { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RectI rect);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(System.Drawing.Point p, uint flags);
        [DllImport("Shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        internal static Rectangle Bounds(Window window)
        {
            RectI native;
            if (GetWindowRect(new WindowInteropHelper(window).Handle, out native))
                return Rectangle.FromLTRB(native.Left, native.Top, native.Right, native.Bottom);
            return Rectangle.Empty;
        }
        private static double Scale(Rectangle area)
        {
            uint x, y;
            var point = new System.Drawing.Point(area.Left + area.Width/2, area.Top + area.Height/2);
            try { if (GetDpiForMonitor(MonitorFromPoint(point, 2), 0, out x, out y) == 0 && x > 0) return x/96.0; }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            return 1.0;
        }
        internal static System.Drawing.Point Fit(Rectangle area, int x, int y, int width, int height)
        {
            return new System.Drawing.Point(Math.Max(area.Left, Math.Min(x, area.Right - width)),
                                           Math.Max(area.Top, Math.Min(y, area.Bottom - height)));
        }
        private static void Move(Window w, System.Drawing.Point p)
        {
            SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, p.X, p.Y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        }
        internal static void Place(Window w, Preferences prefs)
        {
            var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            if (prefs.X.HasValue && prefs.Y.HasValue)
                area = Forms.Screen.FromPoint(new System.Drawing.Point(prefs.X.Value, prefs.Y.Value)).WorkingArea;
            double scale = Scale(area);
            int width = (int)Math.Ceiling(w.Width*scale), height = (int)Math.Ceiling(w.Height*scale);
            Move(w, Fit(area, prefs.X ?? (area.Right - width - (int)(24*scale)), prefs.Y ?? (area.Top + (int)(24*scale)), width, height));
        }
        internal static System.Drawing.Point WatchPosition(Rectangle area, int width, int height, double scale)
        {
            int gap = (int)Math.Round(12 * scale);
            return Fit(area, area.Right - width - gap, area.Bottom - height - gap, width, height);
        }
        internal static void DockWatch(Window w)
        {
            // Use physical pixels for both the HWND and the work area, including taskbars on other edges.
            var screen = Forms.Screen.PrimaryScreen;
            var rect = Bounds(w);
            if (screen == null || rect.Width <= 0 || rect.Height <= 0) return;
            var area = screen.WorkingArea;
            var p = WatchPosition(area, rect.Width, rect.Height, Scale(area));
            if (p != rect.Location) Move(w, p);
        }
        internal static void Restore(Window w, Rectangle previous, Rectangle previousArea)
        {
            if (previous.IsEmpty) return;
            var area = Forms.Screen.FromRectangle(previous).WorkingArea;
            var rect = Bounds(w);
            // Respect a deliberately overhanging instrument unless the display configuration changed.
            var p = area == previousArea ? previous.Location :
                Fit(area, previous.Left, previous.Top, rect.Width, rect.Height);
            if (p != rect.Location) Move(w, p);
        }
        internal static void Clamp(Window w)
        {
            var rect = Bounds(w);
            if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0) return;
            var area = Forms.Screen.FromRectangle(rect).WorkingArea;
            var p = Fit(area, rect.X, rect.Y, rect.Width, rect.Height);
            if (p.X != rect.X || p.Y != rect.Y) Move(w, p);
        }
        internal static void Remember(Window w, Preferences prefs)
        {
            var rect = Bounds(w);
            if (rect.IsEmpty || w.WindowState != WindowState.Normal) return;
            prefs.X = rect.Left; prefs.Y = rect.Top;
        }
    }
}
