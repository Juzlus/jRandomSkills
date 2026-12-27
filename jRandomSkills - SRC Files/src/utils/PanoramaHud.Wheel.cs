using CounterStrikeSharp.API.Core;
using src.player;

namespace src.utils
{
    public static partial class PanoramaHud
    {
        private const string WheelId = "js-wheel";
        private const string SpinId = "js-spin";
        private const string PointerId = "js-ptr";
        private const int Wedges = 12;
        private const float WedgeAngle = 360f / Wedges;
        private const int SpinDelayTicks = 6;
        private const int ResultHoldTicks = 112;
        private const int ResultWaitTicks = 96;
        private const int MinTickGap = 5;
        private const double SpinPower = 2.6;
        private const double SpinRamp = 0.06;
        private static readonly int[] SpinTurns = [2, 4, 6];
        private static readonly int[] SpinJitter = [-9, 2, 10];
        private static readonly string[] WedgeIds = [.. Enumerable.Range(0, Wedges).Select(i => "js-w" + i)];
        private static readonly string[] WedgeIconIds = [.. Enumerable.Range(0, Wedges).Select(i => "js-wi" + i)];

        public const float MinWheelSeconds = 2f;
        public const float MaxWheelSeconds = 8f;

        private sealed class Wheel
        {
            public required Skills[] Slots;
            public int StartTick;
            public int DurationTicks;
            public int TotalAngle;
            public string SpinClass = "";
            public string TimeClass = "";
            public bool Spinning;
            public int Passed;
            public int LastSoundTick;
            public int DoneTick;
        }

        private static int wheelsRunning;

        public static float WheelSeconds(float available)
        {
            float seconds = Math.Min(Config.LoadedConfig.SkillWheel.Seconds, available);
            seconds = MathF.Floor(Math.Min(seconds, MaxWheelSeconds) * 2f) / 2f;
            return seconds < MinWheelSeconds ? 0f : seconds;
        }

        public static float WheelLeadSeconds => SpinDelayTicks / 64f;

        public static bool StartWheel(CCSPlayerController player, Skills winner, float seconds, bool vip = false)
        {
            if (winner == Skills.None || !Active(player)) return false;

            var view = GetView(player);
            if (view.Editing || PrefsOf(player, view).Hidden(LayoutSpec, WheelElement)) return false;
            if (PlayerManager.GetPlayer(player)?.HideHUD >= SkillUtils.Tick) return false;

            StopWheel(player, view);

            int turn = seconds < 3.5f ? 0 : seconds < 6f ? 1 : 2;
            int jitter = Random.Shared.Next(SpinJitter.Length);
            view.Wheel = new Wheel
            {
                Slots = WheelSlots(winner),
                StartTick = SkillUtils.Tick + SpinDelayTicks,
                DurationTicks = (int)(seconds * 64),
                TotalAngle = SpinTurns[turn] * 360 + SpinJitter[jitter],
                SpinClass = $"sp-{turn}{jitter}",
                TimeClass = "t-" + (int)MathF.Round(seconds * 10),
            };
            wheelsRunning = Math.Max(wheelsRunning, 1);

            for (int i = 0; i < Wedges; i++)
                DrawWedge(player, view, i, view.Wheel.Slots[i]);

            SetVar(player, view, WheelId, "name", "");
            SetVar(player, view, WheelId, "sub", Plain(player.GetTranslationWithoutIlliterate("drawing_skill")));
            SetClass(player, view, WheelId, "is-done", false);
            SwapClass(player, view, WheelId, "color", "");
            SetClass(player, view, WheelId, "is-vip", vip);
            if (vip) SetVar(player, view, WheelId, "vip", player.GetTranslationWithoutIlliterate("wheel_vip"));
            SetClass(player, view, SkillId, OffClass, true);
            SetClass(player, view, WheelId, OffClass, false);
            return true;
        }

        private static Skills[] WheelSlots(Skills winner)
        {
            var pool = SkillData.GetSnapshot().Select(info => info.Skill).Where(skill => skill != Skills.None && skill != winner).ToArray();
            Random.Shared.Shuffle(pool);

            var slots = new Skills[Wedges];
            slots[0] = winner;
            for (int i = 1; i < Wedges; i++)
                slots[i] = pool.Length == 0 ? winner : pool[i % pool.Length];
            return slots;
        }

        private static string SkillColor(Skills skill) => ColorClass(SkillsInfo.GetSkillConfig(skill)?.Color);

        private static void DrawWedge(CCSPlayerController player, View view, int slot, Skills skill)
        {
            SetIcon(player, view, WedgeIconIds[slot], skill);
            SwapClass(player, view, WedgeIds[slot], "color", SkillColor(skill));
        }

        private static double SpinProgress(double time)
        {
            static double Ease(double x) => 1 - Math.Pow(1 - x, SpinPower);
            double speed = SpinPower * Math.Pow(1 - SpinRamp, SpinPower - 1);
            double lead = speed * SpinRamp / 2;
            double progress = time < SpinRamp ? speed * time * time / (2 * SpinRamp) : lead + Ease(time) - Ease(SpinRamp);
            return progress / (lead + 1 - Ease(SpinRamp));
        }

        private static void TickWheels(int tick)
        {
            int running = 0;
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                if (player == null || !player.IsValid || !views.TryGetValue(player.Slot, out var view) || view.Key != player.Key() || view.Wheel == null)
                    continue;

                running++;
                TickWheel(player, view, view.Wheel, tick);
            }
            wheelsRunning = running;
        }

        private static void TickWheel(CCSPlayerController player, View view, Wheel wheel, int tick)
        {
            if (!IsAlive(player) || layout is not { IsValid: true })
            {
                StopWheel(player, view);
                return;
            }

            if (tick < wheel.StartTick) return;

            if (!wheel.Spinning)
            {
                wheel.Spinning = true;
                foreach (string id in SpinPanels)
                {
                    SwapClass(player, view, id, "time", wheel.TimeClass);
                    SwapClass(player, view, id, "spin", wheel.SpinClass);
                }
                ShowPointed(player, view, wheel, 0);
            }

            if (wheel.DoneTick != 0)
            {
                if (tick - wheel.DoneTick >= ResultHoldTicks) StopWheel(player, view);
                return;
            }

            int elapsed = tick - wheel.StartTick;
            if (elapsed < wheel.DurationTicks)
            {
                double angle = wheel.TotalAngle * SpinProgress((double)elapsed / wheel.DurationTicks);
                int passed = (int)Math.Floor((angle + WedgeAngle / 2) / WedgeAngle);
                if (passed == wheel.Passed) return;

                wheel.Passed = passed;
                if (tick - wheel.LastSoundTick < MinTickGap) return;

                wheel.LastSoundTick = tick;
                ShowPointed(player, view, wheel, passed);
                PlayWheelSound(player, Config.LoadedConfig.SkillWheel.TickSound);
                return;
            }

            var info = PlayerManager.GetPlayer(player);
            bool pending = info == null || info.IsDrawing || info.Skill == Skills.None;
            if (pending && elapsed < wheel.DurationTicks + ResultWaitTicks) return;

            FinishWheel(player, view, wheel, pending ? wheel.Slots[0] : info!.Skill, info?.SkillChance);
            wheel.DoneTick = tick;
        }

        private static readonly string[] SpinPanels = [SpinId, PointerId];

        private static void ShowPointed(CCSPlayerController player, View view, Wheel wheel, int passed) =>
            SetVar(player, view, WheelId, "name", Plain(player.GetSkillName(wheel.Slots[(Wedges - passed % Wedges) % Wedges])));

        private static void FinishWheel(CCSPlayerController player, View view, Wheel wheel, Skills skill, float? chance)
        {
            if (wheel.Slots[0] != skill) DrawWedge(player, view, 0, skill);

            string rarity = RarityManager.Parse(SkillsInfo.GetSkillConfig(skill)?.Rarity).ToString().ToLowerInvariant();
            SetVar(player, view, WheelId, "name", Plain(player.GetSkillName(skill, chance)));
            SetVar(player, view, WheelId, "sub", player.GetTranslationWithoutIlliterate("rarity_" + rarity));
            SwapClass(player, view, WheelId, "color", SkillColor(skill));
            SetClass(player, view, WheelId, "is-done", true);
            PlayWheelSound(player, Config.LoadedConfig.SkillWheel.ResultSound);
        }

        private static void PlayWheelSound(CCSPlayerController player, string sound)
        {
            float volume = Config.LoadedConfig.SkillWheel.SoundVolume;
            if (volume > 0f && !string.IsNullOrWhiteSpace(sound))
                SkillUtils.EmitSoundToPlayer(player, sound, volume);
        }

        private static void StopWheel(CCSPlayerController player, View view)
        {
            if (view.Wheel == null) return;

            view.Wheel = null;
            SetClass(player, view, WheelId, OffClass, true);
            foreach (string id in SpinPanels)
            {
                SwapClass(player, view, id, "spin", "");
                SwapClass(player, view, id, "time", "");
            }
        }
    }
}
