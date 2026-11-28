using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DotsScreen {
    // The UI and the future connector consume these same immutable frame objects.
    public sealed class Frame {
        public readonly string Id;
        public readonly DateTime CapturedUtc;
        public readonly DateTime CaptureCompletedUtc;
        readonly string capturedLocal;
        public readonly string TimeZoneId;
        public readonly Rectangle Bounds;
        public readonly string Display;
        public readonly byte[] Jpeg;
        internal NativeSurface[] SurfacesBefore,SurfacesAfter;
        internal bool OnDemand;
        internal long RollingIndex;
        public readonly long CaptureMilliseconds;
        public Frame(Rectangle bounds, string display, byte[] jpeg, long elapsed, DateTime capturedUtc, DateTime completedUtc, string originalId = null, string originalLocal = null, string originalZone = null) {
            Id = originalId ?? Guid.NewGuid().ToString("N"); CapturedUtc = capturedUtc; CaptureCompletedUtc = completedUtc;
            capturedLocal = originalLocal ?? new DateTimeOffset(capturedUtc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", System.Globalization.CultureInfo.InvariantCulture);
            TimeZoneId = originalZone ?? TimeZoneInfo.Local.Id;
            Bounds = bounds; Display = display; Jpeg = jpeg; CaptureMilliseconds = elapsed;
        }
        public object Metadata() {
            return new { id = Id, capturedUtc = CapturedUtc.ToString("o"), capturedLocal = LocalTime,
                timeZoneId = TimeZoneId, captureCompletedUtc = CaptureCompletedUtc.ToString("o"), display = Display,
                x = Bounds.X, y = Bounds.Y, width = Bounds.Width, height = Bounds.Height,
                localStaticTargetEvidence = SurfacesBefore!=null&&SurfacesAfter!=null,
                bytes = Jpeg.Length, captureMilliseconds = CaptureMilliseconds,
                captureMode = OnDemand?"on_demand":"rolling", mimeType = "image/jpeg" };
        }
        public string LocalTime { get { return capturedLocal; } }
        public Bitmap Decode() {
            using (var stream = new MemoryStream(Jpeg)) using (var image = Image.FromStream(stream)) return new Bitmap(image);
        }
    }

    public sealed class CaptureEngine : IDisposable {
        public event Action<Frame> FrameCaptured;
        public const long MemoryLimitBytes = 256L * 1024 * 1024;
        public const int Interval = 500;
        int retentionSeconds = 300;
        int intervalMs=500,capacityIntervalMs=500;
        public int IntervalMs { get { lock(gate)return intervalMs; } }
        public void SetInterval(int milliseconds){if(milliseconds<250||milliseconds>5000)throw new ArgumentException("Capture interval must be 250..5000 ms.");lock(gate){if(intervalMs==milliseconds)return;intervalMs=milliseconds;capacityIntervalMs=Math.Min(capacityIntervalMs,milliseconds);if(running)timer.Change(0,intervalMs);if(frames.Count>0)Prune(frames[frames.Count-1].CapturedUtc);}}
        public int Capacity { get { lock (gate) return (int)Math.Ceiling(retentionSeconds * 1000.0 / capacityIntervalMs); } }
        public int RetentionSeconds { get { lock (gate) return retentionSeconds; } }
        readonly object gate = new object();
        readonly List<Frame> frames = new List<Frame>();
        readonly System.Threading.Timer timer;
        bool running;
        bool disposed;
        int busy;
        long generation;
        Rectangle bounds;
        string display;
        string lastError;
        long total, bufferedBytes;
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        public CaptureEngine() { timer = new System.Threading.Timer(Tick, null, Timeout.Infinite, Timeout.Infinite); }
        public void SetRetention(int seconds) {
            if (seconds != 10 && seconds != 60 && seconds != 300) throw new ArgumentException("Retention must be 10, 60, or 300 seconds.");
            lock (gate) { retentionSeconds = seconds; if (frames.Count > 0) Prune(frames[frames.Count-1].CapturedUtc); }
        }
        void Prune(DateTime newest) {
            var cutoff = newest.AddSeconds(-retentionSeconds);
            while (frames.Count > 0 && (frames.Count > Capacity || frames[0].CapturedUtc < cutoff)) {
                if (frames.Count == 1 || frames[0].Jpeg != frames[1].Jpeg)
                    bufferedBytes -= frames[0].Jpeg.Length;
                frames.RemoveAt(0);
            }
            while (bufferedBytes > MemoryLimitBytes)
                ThinHistory(newest.AddSeconds(-30));
        }
        void ThinHistory(DateTime recentCutoff) {
            int removeFirst = 0, removeCount = 0;
            double smallestGap = double.PositiveInfinity;
            // Equal consecutive captures share their bytes, so removing a group frees one image.
            for (int first = 0, end = 0; first < frames.Count; first = end) {
                for (end = first+1; end < frames.Count && frames[end].Jpeg == frames[first].Jpeg; end++) {}
                if (first == 0) {
                    removeCount = end;
                    continue;
                }
                if (end == frames.Count) break;
                var gap = (frames[end].CapturedUtc - frames[first-1].CapturedUtc).TotalSeconds;
                // Favor recent detail and distribute the surviving older frames across time.
                if (frames[end-1].CapturedUtc >= recentCutoff) gap *= 4;
                if (gap >= smallestGap) continue;
                smallestGap = gap;
                removeFirst = first;
                removeCount = end-first;
            }
            // If only the two endpoints remain, keep the latest even when both cannot fit.
            bufferedBytes -= frames[removeFirst].Jpeg.Length;
            frames.RemoveRange(removeFirst, removeCount);
        }
        void StoreRollingFrame(Frame frame) {
            if (frames.Count == 0 || frames[frames.Count-1].Jpeg != frame.Jpeg)
                bufferedBytes += frame.Jpeg.Length;
            frame.RollingIndex = ++total;
            frames.Add(frame);
            Prune(frame.CapturedUtc);
        }
        public void SelectDisplay(Screen screen) {
            lock (gate) { ResetHistory(); bounds = screen.Bounds; display = screen.DeviceName; lastError = null; }
        }
        public void Start() {
            lock (gate) { if (disposed) return; running = true; lastError = null; }
            timer.Change(0, IntervalMs);
        }
        public void Pause() {
            lock (gate) { running = false; generation++; }
            timer.Change(Timeout.Infinite, Timeout.Infinite);
        }
        void ResetHistory() { frames.Clear(); bufferedBytes = 0; generation++; }
        public void Clear() { lock (gate) { ResetHistory(); } }
        public Frame[] Snapshot() { lock (gate) return frames.ToArray(); }
        public string SelectedDisplay { get { lock (gate) return display; } }
        public Frame Find(string id) { lock (gate) return frames.FirstOrDefault(f => f.Id == id); }
        internal static long MissingSamples(Frame[] samples) {
            return samples.Length < 2 ? 0 : samples.Max(frame => frame.RollingIndex) - samples.Min(frame => frame.RollingIndex) + 1 - samples.Length;
        }
        public object Status() {
            lock (gate) return new { running = running, count = frames.Count, capacity = Capacity,
                intervalMs = IntervalMs, totalCaptured = total, bufferedBytes = bufferedBytes,
                retentionTargetSeconds = retentionSeconds, memoryLimitBytes = MemoryLimitBytes,
                missingInteriorFrames = frames.Count < 2 ? 0 : frames[frames.Count-1].RollingIndex - frames[0].RollingIndex + 1 - frames.Count,
                oldestUtc = frames.Count == 0 ? null : frames[0].CapturedUtc.ToString("o"),
                availableSpanSeconds = frames.Count < 2 ? 0 : (frames[frames.Count-1].CapturedUtc - frames[0].CapturedUtc).TotalSeconds,
                display = display, error = lastError, latestUtc = frames.Count == 0 ? null : frames[frames.Count-1].CapturedUtc.ToString("o") };
        }
        internal Frame Latest(){lock(gate)return frames.LastOrDefault();}
        public bool Running { get { lock (gate) return running; } }
        public string Error { get { lock (gate) return lastError; } }
        Screen BeginDisplayCapture(string displayId,out long version){
            lock(gate){
                if(!running)throw new InvalidOperationException("Start capture before requesting a display view.");
                version=generation;
            }
            var screen=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==displayId);
            if(screen==null)throw new ArgumentException("That display is disconnected or unknown. Query screen_displays again.");
            return screen;
        }
        void CompleteDisplayCapture(string displayId,Rectangle area,long version){
            lock(gate){
                if(!running||version!=generation)throw new InvalidOperationException("Capture changed while acquiring the display view. Request a new view.");
                if(displayId==display&&area==bounds)lastError=null;
            }
        }
        internal Frame CaptureDisplay(string displayId,Action<Bitmap> inspect=null){
            long version;
            var screen=BeginDisplayCapture(displayId,out version);
            var frame=Capture(screen.Bounds,screen.DeviceName,inspect);
            frame.OnDemand=true;
            CompleteDisplayCapture(displayId,frame.Bounds,version);
            return frame;
        }
        internal Bitmap CaptureRegion(string displayId,Func<Size,Rectangle> crop,out Rectangle displayBounds){
            long version;
            var screen=BeginDisplayCapture(displayId,out version);
            displayBounds=screen.Bounds;
            CheckDisplay(displayBounds,displayId);
            var region=crop(displayBounds.Size);
            if(region.Width<=0||region.Height<=0||!new Rectangle(Point.Empty,displayBounds.Size).Contains(region))
                throw new ArgumentException("Capture region is outside the display.");
            region.Offset(displayBounds.Location);
            var bitmap=CopyDesktopPixels(region);
            try{CompleteDisplayCapture(displayId,displayBounds,version);return bitmap;}
            catch{bitmap.Dispose();throw;}
        }
        static void CheckDisplay(Rectangle area,string source){
            // Locked/secure desktops must never be reported as a successful current capture.
            IntPtr desktop = OpenInputDesktop(0, false, 0x0100);
            if (desktop == IntPtr.Zero) throw new InvalidOperationException("Desktop is locked or unavailable. Unlock it to resume capture.");
            CloseDesktop(desktop);
            if (area.Width <= 0 || area.Height <= 0) throw new InvalidOperationException("Select an available display.");
            if (!Screen.AllScreens.Any(s => s.DeviceName == source && s.Bounds == area))
                throw new InvalidOperationException("Display layout changed. Pause and select a display again.");
        }
        static Bitmap CopyDesktopPixels(Rectangle area){
            var bitmap=new Bitmap(area.Width,area.Height,PixelFormat.Format24bppRgb);
            try{
                using(var graphics=Graphics.FromImage(bitmap))graphics.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
                return bitmap;
            }catch{bitmap.Dispose();throw;}
        }
        static byte[] ReuseUnchangedImage(byte[] previous, byte[] encoded) {
            if (previous == null || previous.Length != encoded.Length) return encoded;
            for (int i = 0; i < encoded.Length; i++)
                if (previous[i] != encoded[i]) return encoded;
            return previous;
        }
        static Frame Capture(Rectangle area,string source,Action<Bitmap> inspect=null,byte[] previousImage=null){
            CheckDisplay(area,source);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            DateTime capturedUtc = DateTime.UtcNow;
            DateTime completedUtc;
            byte[] encoded;
            var surfacesBefore=NativeSurface.Snapshot();
            NativeSurface[] surfacesAfter;
            using (var bitmap = CopyDesktopPixels(area)) {
                completedUtc = DateTime.UtcNow;
                surfacesAfter=NativeSurface.Snapshot();
                if(inspect!=null)inspect(bitmap);
                using (var stream = new MemoryStream()) {
                    var codec = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
                    using (var options = new EncoderParameters(1)) {
                        options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
                        bitmap.Save(stream, codec, options);
                    }
                    encoded = stream.ToArray();
                }
            }
            if (encoded.LongLength > MemoryLimitBytes) throw new InvalidOperationException("A single capture exceeds the 256 MB history limit. Select a smaller display.");
            // A static screen retains every observation and target snapshot, with one copy of its pixels.
            var image = ReuseUnchangedImage(previousImage, encoded);
            var frame = new Frame(area, source, image, clock.ElapsedMilliseconds, capturedUtc, completedUtc);
            frame.SurfacesBefore=surfacesBefore;frame.SurfacesAfter=surfacesAfter;
            return frame;
        }
        void Tick(object unused) {
            if (Interlocked.Exchange(ref busy, 1) != 0) return;
            long version = 0;
            try {
                Rectangle area; string source; byte[] previousImage;
                lock (gate) {
                    if (!running || disposed) return;
                    area = bounds; source = display; version = generation;
                    previousImage = frames.Count == 0 ? null : frames[frames.Count-1].Jpeg;
                }
                var frame=Capture(area,source,previousImage:previousImage);
                lock (gate) {
                    if (!running || disposed || generation != version) return;
                    StoreRollingFrame(frame);
                    lastError = null;
                }
                var observer=FrameCaptured;if(observer!=null){var observed=Latest();if(observed!=null)try{observer(observed);}catch{}}
            } catch (Exception error) {
                lock (gate) { if (generation == version && running) lastError = error.Message; }
            } finally { Interlocked.Exchange(ref busy, 0); }
        }
        public void Dispose() { lock (gate) { disposed = true; running = false; ResetHistory(); } timer.Dispose(); }
    }
}
