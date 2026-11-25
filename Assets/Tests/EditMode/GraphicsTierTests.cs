using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class GraphicsTierTests
    {
        static HardwareInfo Pc(string gpu, int vram, int ram = 16000, int cores = 8, int w = 1920, int h = 1080) =>
            new HardwareInfo { GpuName = gpu, VramMB = vram, RamMB = ram, Cores = cores, ShaderLevel = 50, ScreenWidth = w, ScreenHeight = h };

        static GraphicsTier Pick(HardwareInfo hw) => GraphicsTierPicker.Pick(hw, out _);

        [Test]
        public void Hardware_picks_the_starting_tier()
        {
            Assert.AreEqual(GraphicsTier.Low, Pick(Pc("Intel(R) UHD Graphics", 2048, cores: 20)), "basic integrated");
            Assert.AreEqual(GraphicsTier.Low, Pick(Pc("AMD Radeon(TM) Graphics", 4096)), "small APU");
            Assert.AreEqual(GraphicsTier.Medium, Pick(Pc("Intel(R) Iris(R) Xe Graphics", 8000)), "strong integrated");
            Assert.AreEqual(GraphicsTier.Medium, Pick(Pc("AMD Radeon 780M Graphics", 4096)), "strong APU");
            Assert.AreEqual(GraphicsTier.Medium, Pick(Pc("NVIDIA GeForce GTX 1050 Ti", 4096)), "older card");
            Assert.AreEqual(GraphicsTier.Low, Pick(Pc("NVIDIA GeForce GT 730", 2048)), "tiny card");
            Assert.AreEqual(GraphicsTier.High, Pick(Pc("NVIDIA GeForce RTX 3060", 12288)), "good card");
            Assert.AreEqual(GraphicsTier.High, Pick(Pc("Intel(R) Arc(TM) A770 Graphics", 16000)), "discrete Arc is a card, not integrated");
        }

        [Test]
        public void Weak_machines_go_low_whatever_the_card()
        {
            Assert.AreEqual(GraphicsTier.Low, Pick(new HardwareInfo { GpuName = "Microsoft Basic Render Driver", VramMB = 0, RamMB = 16000, Cores = 8 }));
            Assert.AreEqual(GraphicsTier.Low, Pick(new HardwareInfo { GpuName = "Some GPU", NoGpu = true }));
            Assert.AreEqual(GraphicsTier.Low, Pick(Pc("NVIDIA GeForce RTX 3060", 12288, ram: 4096)), "4 GB of RAM");
            Assert.AreEqual(GraphicsTier.Low, Pick(Pc("NVIDIA GeForce RTX 3060", 12288, cores: 2)), "2 CPU threads");
            var old = Pc("NVIDIA GeForce RTX 3060", 12288);
            old.ShaderLevel = 35;
            Assert.AreEqual(GraphicsTier.Low, Pick(old), "shader model 3.5");
        }

        [Test]
        public void A_big_screen_costs_one_tier_unless_the_card_is_big()
        {
            Assert.AreEqual(GraphicsTier.Medium, Pick(Pc("NVIDIA GeForce RTX 3060", 8192, w: 3840, h: 2160)));
            Assert.AreEqual(GraphicsTier.High, Pick(Pc("NVIDIA GeForce RTX 4080", 16384, w: 3840, h: 2160)));
            GraphicsTierPicker.Pick(Pc("NVIDIA GeForce RTX 3060", 8192, w: 3840, h: 2160), out string why);
            StringAssert.Contains("big screen", why);
        }

        // ---------------------------------------------------------------- frame-rate governor

        /// <summary>Feeds frames at a steady rate; returns the first non-zero decision and when it came.</summary>
        static int Run(FrameRateGovernor g, float fps, float seconds, out float at, int target = 0)
        {
            float dt = 1f / fps;
            for (float t = 0f; t < seconds; t += dt)
            {
                int d = g.Step(dt, target);
                if (d != 0) { at = t; return d; }
            }
            at = seconds;
            return 0;
        }

        [Test]
        public void Slow_frames_go_down_after_the_warmup_and_a_few_seconds()
        {
            var g = new FrameRateGovernor();
            Assert.AreEqual(-1, Run(g, 25f, 20f, out float at));
            Assert.AreEqual(g.WarmupSeconds + g.DownSeconds, at, 0.6f, "not during loading, then 3 s of slowness");
            Assert.AreEqual(0, Run(g, 25f, g.CooldownSeconds - 0.1f, out _), "cooldown: the new settings get time to show");
            Assert.AreEqual(-1, Run(g, 25f, 10f, out _), "still slow: down again");
        }

        [Test]
        public void One_hitch_is_not_slowness()
        {
            var g = new FrameRateGovernor();
            Run(g, 60f, 5f, out _);
            Assert.AreEqual(0, g.Step(1.5f, 0), "a 1.5 s loading hitch");
            Assert.AreEqual(0, Run(g, 60f, 10f, out _));
            Assert.AreEqual(60f, g.AverageFps, 1f);
        }

        [Test]
        public void A_frame_rate_lock_is_not_slowness_and_hides_the_headroom()
        {
            var g = new FrameRateGovernor();
            Assert.AreEqual(0, Run(g, 30f, 30f, out _, target: 30), "locked to 30 fps (F1)");
            Assert.AreEqual(-1, Run(g, 20f, 10f, out _, target: 30), "but 20 fps under a 30 lock is slow");

            var vsync = new FrameRateGovernor();
            Assert.AreEqual(0, Run(vsync, 60f, 60f, out _), "60 fps: fine, stay");
            var capped = new FrameRateGovernor();
            Assert.AreEqual(0, Run(capped, 144f, 60f, out _, target: 60), "a 60 lock: no way to know there is room");
        }

        [Test]
        public void Lots_of_headroom_goes_up_but_only_after_a_long_while()
        {
            var g = new FrameRateGovernor();
            Assert.AreEqual(+1, Run(g, 200f, 30f, out float at));
            Assert.AreEqual(g.WarmupSeconds + g.UpSeconds, at, 0.6f);
            Assert.AreEqual(0, Run(new FrameRateGovernor(), 90f, 60f, out _), "90 fps: good, but not enough to risk High");
        }
    }
}
