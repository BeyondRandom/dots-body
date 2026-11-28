using System;
namespace DotsScreen {
    internal static class ObservationLifetime {
        public const int Milliseconds=300000;
        public static bool Fits(DateTime capturedUtc,int plannedMilliseconds){
            double age=(DateTime.UtcNow-capturedUtc).TotalMilliseconds;
            return age>=0&&plannedMilliseconds>=0&&age+plannedMilliseconds<=Milliseconds;
        }
    }
}
