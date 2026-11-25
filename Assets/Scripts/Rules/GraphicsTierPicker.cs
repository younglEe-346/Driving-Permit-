using System;

namespace DrivingPermit.Rules
{
    /// <summary>The three graphics settings. The numbers are the quality level indexes.</summary>
    public enum GraphicsTier { Low = 0, Medium = 1, High = 2 }

    /// <summary>What the machine reports about itself (Unity's SystemInfo, copied so tests need no GPU).</summary>
    public struct HardwareInfo
    {
        public string GpuName;
        public int VramMB;
        public int RamMB;
        public int Cores;
        /// <summary>Shader model x10 (45 = SM 4.5). 0 = unknown.</summary>
        public int ShaderLevel;
        public int ScreenWidth;
        public int ScreenHeight;
        /// <summary>No real GPU (software rasteriser or a null device).</summary>
        public bool NoGpu;
    }

    /// <summary>
    /// Picks a starting graphics tier from the hardware, before a single frame is timed.
    /// <list type="bullet">
    /// <item>No real GPU, an old shader model or under 6 GB of RAM: Low.</item>
    /// <item>Basic integrated graphics (Intel HD / UHD, small AMD APUs): Low. Their "video memory"
    /// is borrowed system RAM, so the size they report means nothing: the name decides.</item>
    /// <item>Strong integrated graphics (Intel Iris Xe / Arc, Radeon 680M and up, Apple M): Medium.</item>
    /// <item>A graphics card: High with 6 GB+ and 6+ CPU threads, Medium with 2.5 GB+, else Low.</item>
    /// <item>Above 2560x1600 a card under 10 GB drops one tier (twice the pixels to fill).</item>
    /// </list>
    /// The frame-rate governor then corrects the guess from real frame times.
    /// </summary>
    public static class GraphicsTierPicker
    {
        static readonly string[] Software = { "microsoft basic render", "llvmpipe", "swiftshader", "softpipe", "lavapipe" };
        static readonly string[] StrongIntegrated =
        {
            "iris", "arc(tm) graphics", "arc graphics",
            "radeon 680m", "radeon 760m", "radeon 780m", "radeon 880m", "radeon 890m", "radeon 8060s", "radeon 8050s",
            "apple m",
        };
        static readonly string[] WeakIntegrated =
        {
            "intel(r) hd", "intel hd", "intel(r) uhd", "intel uhd", "uhd graphics", "hd graphics",
            "radeon(tm) graphics", "radeon graphics", "radeon(tm) vega", "radeon vega", "vega 3", "vega 6", "vega 8",
            "radeon 610m", "radeon 660m",
            "mali", "adreno", "powervr",
        };

        public static GraphicsTier Pick(HardwareInfo hw, out string reason)
        {
            string gpu = (hw.GpuName ?? "").ToLowerInvariant();

            if (hw.NoGpu || Has(gpu, Software)) { reason = "no graphics card (software drawing)"; return GraphicsTier.Low; }
            if (hw.ShaderLevel > 0 && hw.ShaderLevel < 45) { reason = $"old graphics (shader model {hw.ShaderLevel / 10f:0.0})"; return GraphicsTier.Low; }
            if (hw.RamMB > 0 && hw.RamMB < 6000) { reason = $"{hw.RamMB / 1024f:0.#} GB of RAM"; return GraphicsTier.Low; }

            GraphicsTier tier;
            if (Has(gpu, StrongIntegrated)) { tier = GraphicsTier.Medium; reason = "strong integrated graphics"; }
            else if (Has(gpu, WeakIntegrated)) { tier = GraphicsTier.Low; reason = "integrated graphics"; }
            else if (hw.VramMB >= 6000 && hw.Cores >= 6) { tier = GraphicsTier.High; reason = $"graphics card, {hw.VramMB / 1024f:0.#} GB"; }
            else if (hw.VramMB >= 2500) { tier = GraphicsTier.Medium; reason = $"graphics card, {hw.VramMB / 1024f:0.#} GB"; }
            else { tier = GraphicsTier.Low; reason = $"small graphics card, {hw.VramMB / 1024f:0.#} GB"; }

            if (hw.Cores > 0 && hw.Cores < 4 && tier > GraphicsTier.Low)
            {
                tier = GraphicsTier.Low;
                reason += $", only {hw.Cores} CPU threads";
            }
            long pixels = (long)hw.ScreenWidth * hw.ScreenHeight;
            if (pixels > 2560L * 1600L && hw.VramMB < 10000 && tier > GraphicsTier.Low)
            {
                tier--;
                reason += $", big screen {hw.ScreenWidth}x{hw.ScreenHeight}";
            }
            return tier;
        }

        static bool Has(string name, string[] keys)
        {
            foreach (string k in keys) if (name.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }
}
