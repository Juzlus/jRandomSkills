using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.UserMessages;
using CounterStrikeSharp.API.Modules.Utils;
using src.player.skills;
using src.utils;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using static CounterStrikeSharp.API.Core.Listeners;
using static src.jRandomSkills;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace src.player
{
    public static partial class Event
    {
        private static Timer? setSkillTimer = null;
        private const int MaxSetSkillRetries = 6;
        private static int setSkillRetries;
        private static int gameRulesPolls;
        private static bool setSkillRanThisRound;
        private static DateTime setSkillDueAt = DateTime.MaxValue;
        private static DateTime freezeTimeEnd = DateTime.MinValue;
        private static bool isTransmitRegistered = false;
        public static readonly jSkill_SkillInfo noneSkill = new(Skills.None, SkillsInfo.GetValue<string>(Skills.None, "color"), false);

        private static jSkill_SkillInfo ctSkill = noneSkill;
        private static jSkill_SkillInfo tSkill = noneSkill;
        private static jSkill_SkillInfo allSkill = noneSkill;
        private static List<jSkill_SkillInfo> debugSkills = [.. SkillData.Skills];

        public static SkillsInfo.DefaultSkillInfo[] terroristSkills = [.. SkillsInfo.LoadedConfig.Where(s => s.OnlyTeam == (int)CsTeam.Terrorist)];
        public static SkillsInfo.DefaultSkillInfo[] counterterroristSkills = [.. SkillsInfo.LoadedConfig.Where(s => s.OnlyTeam == (int)CsTeam.CounterTerrorist)];
        private static SkillsInfo.DefaultSkillInfo[] allTeamsSkills = [.. SkillsInfo.LoadedConfig.Where(s => s.OnlyTeam == 0)];

        /// <summary>Rebuilds the per-team skill snapshots after skillsInfo.json was reloaded (css_reload).</summary>
        public static void RefreshTeamSkillSnapshots()
        {
            terroristSkills = [.. SkillsInfo.LoadedConfig.Where(s => s.OnlyTeam == (int)CsTeam.Terrorist)];
            counterterroristSkills = [.. SkillsInfo.LoadedConfig.Where(s => s.OnlyTeam == (int)CsTeam.CounterTerrorist)];
            allTeamsSkills = [.. SkillsInfo.LoadedConfig.Where(s => s.OnlyTeam == 0)];
        }

        private static readonly ConcurrentDictionary<uint, HashSet<Skills>> playersSkills = [];
        public static readonly ConcurrentDictionary<uint, jSkill_SkillInfo> staticSkills = [];
        public static readonly ConcurrentDictionary<uint, uint> playersCustomFOV = [];
        private static readonly object setLock = new();

        public static void Load()
        {
            Instance.RegisterEventHandler<EventPlayerConnectFull>(PlayerConnectFull);
            Instance.RegisterEventHandler<EventPlayerDisconnect>(PlayerDisconnect);
            // Instance.RegisterEventHandler<EventPlayerChat>(PlayerChat);
            Instance.RegisterEventHandler<EventPlayerSpawned>(PlayerSpawned);
            Instance.RegisterEventHandler<EventRoundStart>(RoundStart);
            Instance.RegisterEventHandler<EventRoundEnd>(RoundEnd);
            Instance.RegisterEventHandler<EventRoundFreezeEnd>(RoundFreezeEnd);

            Instance.RegisterEventHandler<EventPlayerDeath>(PlayerDeathPre, HookMode.Pre);
            Instance.RegisterEventHandler<EventPlayerDeath>(PlayerDeath);
            Instance.RegisterEventHandler<EventPlayerBlind>(PlayerBlind);
            Instance.RegisterEventHandler<EventPlayerHurt>(PlayerHurtPre, HookMode.Pre);
            Instance.RegisterEventHandler<EventPlayerHurt>(PlayerHurt);
            Instance.RegisterEventHandler<EventPlayerJump>(PlayerJump);
            Instance.RegisterEventHandler<EventBotTakeover>(BotTakeover);

            Instance.RegisterEventHandler<EventWeaponFire>(WeaponFire);
            Instance.RegisterEventHandler<EventItemEquip>(WeaponEquip);
            Instance.RegisterEventHandler<EventItemPickup>(WeaponPickup);
            Instance.RegisterEventHandler<EventWeaponReload>(WeaponReload);
            Instance.RegisterEventHandler<EventGrenadeThrown>(GrenadeThrown);

            Instance.RegisterEventHandler<EventBombBeginplant>(BombBeginplant);
            Instance.RegisterEventHandler<EventBombAbortplant>(BombAbortplant);
            Instance.RegisterEventHandler<EventBombPlanted>(BombPlanted);
            Instance.RegisterEventHandler<EventBombBegindefuse>(BombBegindefuse);

            Instance.RegisterEventHandler<EventDecoyStarted>(DecoyStarted);
            Instance.RegisterEventHandler<EventDecoyDetonate>(DecoyDetonate);

            Instance.RegisterEventHandler<EventHegrenadeDetonate>(HegrenadeDetonate);

            Instance.RegisterEventHandler<EventSmokegrenadeDetonate>(SmokegrenadeDetonate);
            Instance.RegisterEventHandler<EventSmokegrenadeExpired>(SmokegrenadeExpired);

            Instance.RegisterListener<OnPlayerButtonsChanged>(CheckUseSkill);
            Instance.RegisterListener<OnEntitySpawned>(EntitySpawned);
            Instance.RegisterListener<OnTick>(OnTick);
            Instance.RegisterListener<OnClientPutInServer>(OnPlayerConnectedBot);
            Instance.RegisterListener<OnCustomHudClicked>(PanoramaHud.OnClicked);

            Instance.HookUserMessage(208, PlayerMakeSound);
            Instance.AddCommandListener("say", SearchFromChat);
            Instance.AddCommandListener("say_team", SearchFromTeamChat);
            Instance.HookUserMessage(207, GetPrintToCenterHtml);

            Instance.RegisterListener<OnEntityTakeDamagePre>(OnEntityTakeDamagePre);
            Instance.RegisterListener<OnEntityTakeDamagePost>(OnEntityTakeDamagePost);

            PerfLog.ContextProvider = PerfContext;

            Instance.RegisterEventHandler<EventBulletImpact>(BulletImpact);

            VirtualFunctions.CBaseTrigger_StartTouchFunc.Hook(OnTriggerEnter, HookMode.Post);
            VirtualFunctions.CBaseTrigger_EndTouchFunc.Hook(OnTriggerExit, HookMode.Pre);
            VirtualFunctions.CCSPlayer_ItemServices_CanAcquireFunc.Hook(OnWeaponCanAcquire, HookMode.Pre);
            VirtualFunctions.CCSPlayer_ItemServices_CanAcquireFunc.Hook(OnWeaponCanAcquirePost, HookMode.Post);

            // Disabled after CS2 updates started crashing Linux servers on player join.
            // The hooked native signature is only used to block weapon drops for Iana clones.
            // Keeping the plugin alive is safer than installing a stale global hook at load time.
        }

        public static void Unload()
        {
            // Strip skill effects and tracked entities first, so nothing outlives the plugin.
            TryUnhook(DisableAllCore);
            TryUnhook(RestoreLegacyJump);

            TryUnhook(() => Instance.RemoveListener<OnEntityTakeDamagePre>(OnEntityTakeDamagePre));
            TryUnhook(() => Instance.RemoveListener<OnEntityTakeDamagePost>(OnEntityTakeDamagePost));
            TryUnhook(() => VirtualFunctions.CBaseTrigger_StartTouchFunc.Unhook(OnTriggerEnter, HookMode.Post));
            TryUnhook(() => VirtualFunctions.CBaseTrigger_EndTouchFunc.Unhook(OnTriggerExit, HookMode.Pre));
            TryUnhook(() => VirtualFunctions.CCSPlayer_ItemServices_CanAcquireFunc.Unhook(OnWeaponCanAcquire, HookMode.Pre));
            TryUnhook(() => VirtualFunctions.CCSPlayer_ItemServices_CanAcquireFunc.Unhook(OnWeaponCanAcquirePost, HookMode.Post));
            TryUnhook(() => Instance.UnhookUserMessage(208, PlayerMakeSound));
            TryUnhook(() => Instance.RemoveCommandListener("say", SearchFromChat, HookMode.Pre));
            TryUnhook(() => Instance.RemoveCommandListener("say_team", SearchFromTeamChat, HookMode.Pre));
            TryUnhook(() => Instance.RemoveListener<CheckTransmit>(CheckTransmit));
            TryUnhook(NoRecoil.RestoreSpread);
            TryUnhook(PanoramaHud.Unload);
        }

        private static void TryUnhook(Action unhook)
        {
            try { unhook(); }
            catch (Exception ex) { Server.PrintToConsole($"[jRandomSkills] unhook failed: {ex.Message}"); }
        }

        private static readonly Skills[] lateDamageSkills = [Skills.SecondLife, Skills.Phoenix, Skills.ReZombie];

        private static readonly HashSet<Skills> tickFailuresLogged = [];

        private static void InvokeSkill(Skills skill, string methodName, object[] args)
        {
            try
            {
                Instance.SkillAction(SkillNames.Get(skill), methodName, args);
            }
            catch (Exception ex)
            {
                Server.PrintToConsole($"[jRandomSkills] {skill}.{methodName} failed: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        private static readonly int SkillSlots = Enum.GetValues<Skills>().Max(s => (int)s) + 1;

        private static void DispatchToActiveSkills(string methodName, params object[] args)
        {
            Span<bool> seen = stackalloc bool[SkillSlots];
            foreach (var p in Instance.SkillPlayer)
            {
                if (p.IsDrawing) continue;
                int slot = (int)p.Skill;
                if (seen[slot]) continue;
                seen[slot] = true;
                InvokeSkill(p.Skill, methodName, args);
            }
        }

        private static bool AnyPlayerHasSkill(Skills skill)
        {
            foreach (var p in Instance.SkillPlayer)
                if (!p.IsDrawing && p.Skill == skill) return true;
            return false;
        }

        private static void ReleaseCursesTargeting(uint victimKey)
        {
            foreach (uint curserKey in SkillUtils.GetCursersOf(victimKey))
            {
                if (curserKey == victimKey) continue;

                var curser = PlayerManager.GetController(curserKey);
                if (curser == null) continue;

                if (PlayerManager.GetPlayerByKey(curserKey)?.Skill is not Skills curserSkill || !SkillUtils.IsCurseSkill(curserSkill))
                    continue;

                try
                {
                    Instance.SkillAction(curserSkill.ToString(), "DisableSkill", [curser]);
                }
                catch (Exception ex)
                {
                    Server.PrintToConsole($"[jRandomSkills] {curserSkill}.DisableSkill failed while releasing curse on leaving player: {(ex.InnerException ?? ex).Message}");
                }
            }
        }

        private static void DispatchCheckTransmit(object[] args)
        {
            Span<bool> seen = stackalloc bool[SkillSlots];
            foreach (var p in Instance.SkillPlayer)
            {
                int slot = (int)p.Skill;
                if (seen[slot]) continue;
                seen[slot] = true;
                InvokeSkill(p.Skill, "CheckTransmit", args);
            }
        }

        private static void DispatchOnTakeDamage(CBaseEntity damagedEntity, CTakeDamageInfo damageInfo, object[] args, bool post = false)
        {
            if (!post && Jester.IsHarmlessHit(damagedEntity, damageInfo))
            {
                damageInfo.Damage = 0;
                return;
            }

            Span<bool> seen = stackalloc bool[SkillSlots];
            List<Skills>? deferred = null;

            foreach (var p in Instance.SkillPlayer)
            {
                if (p.IsDrawing) continue;
                int slot = (int)p.Skill;
                if (seen[slot]) continue;
                seen[slot] = true;

                if (Array.IndexOf(lateDamageSkills, p.Skill) >= 0)
                {
                    (deferred ??= []).Add(p.Skill);
                    continue;
                }

                InvokeOnTakeDamage(p.Skill, damagedEntity, damageInfo, args, post);
            }

            if (deferred == null) return;
            foreach (var skill in deferred)
                InvokeOnTakeDamage(skill, damagedEntity, damageInfo, args, post);
        }

        private static void InvokeOnTakeDamage(Skills skill, CBaseEntity damagedEntity, CTakeDamageInfo damageInfo, object[] args, bool post)
        {
            bool debug = Config.DebugEnabled(DebugCategory.Damage);
            if (!debug && (post || !SkillDamage.Enabled))
            {
                InvokeSkill(skill, post ? "OnTakeDamagePost" : "OnTakeDamage", args);
                return;
            }

            float before = damageInfo == null ? 0f : damageInfo.Damage;

            InvokeSkill(skill, post ? "OnTakeDamagePost" : "OnTakeDamage", args);

            float after = damageInfo == null ? 0f : damageInfo.Damage;
            if (!post && after > before) SkillDamage.Changed(skill, damagedEntity, damageInfo, before);
            if (debug && Math.Abs(before - after) > 0.01f)
                Debug.WriteToDebug($"[DMG] {skill} changed damage {before:0.#} -> {after:0.#}{DescribeDamageTarget(damagedEntity)}", DebugCategory.Damage);
        }

        private static string DescribeDamageTarget(CBaseEntity damagedEntity)
        {
            try
            {
                if (damagedEntity == null || !damagedEntity.IsValid) return string.Empty;

                var pawn = damagedEntity.As<CCSPlayerPawn>();
                if (pawn == null || !pawn.IsValid || pawn.DesignerName != "player") return string.Empty;

                var controller = pawn.Controller.Value?.As<CCSPlayerController>();
                if (controller == null || !controller.IsValid) return string.Empty;

                var routed = PlayerManager.GetPlayerEvent(controller) ?? controller;
                string routing = routed.Key() == controller.Key()
                    ? string.Empty
                    : $" routedIdx={routed.Key()} routedSkill={PlayerManager.GetPlayer(routed)?.Skill}";

                return $" on {controller.PlayerName} [idx={controller.Key()} skill={PlayerManager.GetPlayer(controller)?.Skill}{routing}]";
            }
            catch
            {
                return string.Empty;
            }
        }

        private static HookResult SearchFromChat(CCSPlayerController? player, CommandInfo command)
        {
            string text = command.GetArg(1);
            if (player == null || !player.IsValid || text.Length == 0 || text[0] is '!' or '/') return HookResult.Continue;
            return PanoramaHud.TryTypeSearch(player, text) ? HookResult.Handled : HookResult.Continue;
        }

        private static HookResult SearchFromTeamChat(CCSPlayerController? player, CommandInfo command) => SearchFromChat(player, command);

        private static HookResult PlayerMakeSound(UserMessage um)
        {
            lock (setLock)
            {
                SkillSounds.ApplyVolume(um);
                DispatchToActiveSkills("PlayerMakeSound", um);
                return HookResult.Continue;
            }
        }

        private static HookResult GetPrintToCenterHtml(UserMessage um)
        {
            if (!Config.LoadedConfig.HideHudForOtherPlugins && !PanoramaHud.Enabled) return HookResult.Continue;

            int tickCount = SkillUtils.Tick;
            if (tickCount % 10 != 0) return HookResult.Continue;
            
            lock (setLock)
            {
                if (um.ReadUInt("eventid") != 226)
                    return HookResult.Continue;

                var debug = um.DebugString;
                var match = Regex.Match(debug, @"val_string:\s*""(.*?)""");

                if (match.Success)
                {
                    var html = match.Groups[1].Value.Replace("\\'", "'");
                    if (string.IsNullOrEmpty(html)) return HookResult.Continue;
                    
                    bool isOtherPlugin = !html.StartsWith("<jRS/>");

                    var player = um.Recipients.FirstOrDefault();
                    if (player == null || !player.IsValid) return HookResult.Continue;

                    var playerInfo = PlayerManager.GetPlayer(PlayerManager.GetPlayerEvent(player) ?? player);
                    if (playerInfo == null) return HookResult.Continue;

                    if (isOtherPlugin && playerInfo.HideHUD != int.MaxValue)
                    {
                        if (PanoramaHud.Active(player))
                        {
                            PanoramaHud.NoteOtherHtml(player);
                            SkillUtils.SetMenuPaused(player, true);
                        }
                        else if (Config.LoadedConfig.HideHudForOtherPlugins)
                        {
                            playerInfo.HideHUD = tickCount + 15;
                            SkillUtils.SetMenuPaused(player, true);
                        }
                    }
                }

                return HookResult.Continue;
            }
        }

        private static HookResult WeaponFire(EventWeaponFire @event, GameEventInfo info)
        {
            lock (setLock)
            {
                DispatchToActiveSkills("WeaponFire", @event);
                return HookResult.Continue;
            }
        }

        private static bool IsEventAlive(GameEvent? @event) => @event != null && @event.Handle != nint.Zero;

        private static HookResult WeaponEquip(EventItemEquip @event, GameEventInfo info)
        {
            lock (setLock)
            {
                if (!IsEventAlive(@event)) return HookResult.Continue;

                if (@event.Userid is { IsValid: true } equipper)
                    SkillUtils.InvalidateHiddenCache(equipper.Key());
                DispatchToActiveSkills("WeaponEquip", @event);
                return HookResult.Continue;
            }
        }

        private static HookResult WeaponPickup(EventItemPickup @event, GameEventInfo info)
        {
            lock (setLock)
            {
                if (!IsEventAlive(@event)) return HookResult.Continue;

                if (@event.Userid is { IsValid: true } picker)
                    SkillUtils.InvalidateHiddenCache(picker.Key());
                DispatchToActiveSkills("WeaponPickup", @event);
                return HookResult.Continue;
            }
        }

        private static HookResult WeaponReload(EventWeaponReload @event, GameEventInfo info)
        {
            lock (setLock)
            {
                DispatchToActiveSkills("WeaponReload", @event);
                return HookResult.Continue;
            }
        }

        private static HookResult GrenadeThrown(EventGrenadeThrown @event, GameEventInfo info)
        {
            lock (setLock)
            {
                SkillUtils.MarkGrenadeThrown(PlayerManager.GetPlayerEvent(@event.Userid));
                DispatchToActiveSkills("GrenadeThrown", @event);
                return HookResult.Continue;
            }
        }

        private static HookResult PlayerHurtPre(EventPlayerHurt @event, GameEventInfo info)
        {
            lock (setLock)
            {
                try
                {
                    if (@event.DmgHealth <= 0 && @event.DmgArmor <= 0) return HookResult.Continue;

                    var victim = PlayerManager.GetPlayerEvent(@event.Userid);
                    if (victim == null || !victim.IsValid) return HookResult.Continue;

                    var victimInfo = PlayerManager.GetPlayer(victim);
                    if (victimInfo == null || victimInfo.IsDrawing) return HookResult.Continue;

                    bool suppressed = AskSkillSuppressesHit(victimInfo.Skill, @event);

                    if (!suppressed)
                    {
                        var attacker = PlayerManager.GetPlayerEvent(@event.Attacker);
                        if (attacker != null && attacker.IsValid && attacker.Key() != victim.Key())
                        {
                            var attackerInfo = PlayerManager.GetPlayer(attacker);
                            if (attackerInfo != null && !attackerInfo.IsDrawing && attackerInfo.Skill != victimInfo.Skill)
                                suppressed = AskSkillSuppressesHit(attackerInfo.Skill, @event);
                        }
                    }

                    if (!suppressed) return HookResult.Continue;

                    if (@event.DmgArmor > 0)
                    {
                        var pawn = victim.PlayerPawn?.Value;
                        if (pawn != null && pawn.IsValid)
                        {
                            pawn.ArmorValue += @event.DmgArmor;
                            NetStateFast.Changed(pawn, "CCSPlayerPawn", "m_ArmorValue");
                        }
                    }

                    @event.DmgHealth = 0;
                    @event.DmgArmor = 0;
                }
                catch (Exception ex)
                {
                    Debug.WriteToDebug($"PlayerHurtPre failed: {ex.Message}");
                }

                return HookResult.Continue;
            }
        }

        private static bool AskSkillSuppressesHit(Skills skill, EventPlayerHurt @event)
        {
            if (skill == Skills.None) return false;
            return (bool?)Instance.SkillAction(skill.ToString(), "PlayerHurtPre", [@event]) == true;
        }

        private static HookResult PlayerHurt(EventPlayerHurt @event, GameEventInfo info)
        {
            lock (setLock)
            {
                SkillDamage.Hurt(@event);
                DispatchToActiveSkills("PlayerHurt", @event);
                return HookResult.Continue;
            }
        }

        private static HookResult PlayerJump(EventPlayerJump @event, GameEventInfo info)
        {
            lock (setLock)
            {
                OnJump(@event.Userid);
                return HookResult.Continue;
            }
        }

        private const int JumpDedupTicks = 8;
        private static readonly HashSet<Skills> holderJumpSkills = [Skills.Berserker, Skills.Flash, Skills.JumpBan, Skills.JumpingJack];
        private static readonly Dictionary<uint, (bool OnGround, int JumpTick)> jumpStates = [];

        private static void OnJump(CCSPlayerController? player)
        {
            if (player == null || !player.IsValid) return;

            int tick = SkillUtils.Tick;
            uint key = player.Key();
            if (jumpStates.TryGetValue(key, out var state) && tick - state.JumpTick <= JumpDedupTicks) return;
            jumpStates[key] = (false, tick);

            DispatchToActiveSkills("PlayerJump", player);
        }

        private static void DetectJumps()
        {
            bool holders = false, curse = false;
            foreach (var skill in _activeSkillsList)
            {
                if (skill == Skills.JumpCurse) curse = true;
                else if (holderJumpSkills.Contains(skill)) holders = true;
            }

            int curseTeams = curse ? JumpCurse.CursedTeamMask() : 0;
            if (!holders && curseTeams == 0)
            {
                if (jumpStates.Count != 0) jumpStates.Clear();
                return;
            }

            int tick = SkillUtils.Tick;
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                if (player == null || !player.IsValid) continue;

                uint key = player.Key();
                if ((curseTeams & (1 << (int)player.Team)) == 0 && !(holders && IsJumpHolder(player)))
                {
                    jumpStates.Remove(key);
                    continue;
                }

                var pawn = player.PlayerPawn?.Value;
                if (pawn == null || !pawn.IsValid || pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE) continue;

                bool onGround = (pawn.Flags & (uint)PlayerFlags.FL_ONGROUND) != 0;
                jumpStates.TryGetValue(key, out var state);

                if (state.OnGround && !onGround && pawn.AbsVelocity.Z > 200f && tick - state.JumpTick > JumpDedupTicks)
                {
                    jumpStates[key] = (false, tick);
                    DispatchToActiveSkills("PlayerJump", player);
                    continue;
                }

                jumpStates[key] = (onGround, state.JumpTick);
            }
        }

        private static bool IsJumpHolder(CCSPlayerController player)
        {
            var info = PlayerManager.GetPlayer(PlayerManager.GetPlayerEvent(player) ?? player);
            return info != null && holderJumpSkills.Contains(info.Skill);
        }

        private static HookResult BotTakeover(EventBotTakeover @event, GameEventInfo info)
        {
            lock (setLock)
            {
                DispatchToActiveSkills("BotTakeover", @event);
                return HookResult.Continue;
            }
        }

        private static HookResult PlayerBlind(EventPlayerBlind @event, GameEventInfo info)
        {
            lock (setLock)
            {
                DispatchToActiveSkills("PlayerBlind", @event);
                return HookResult.Continue;
            }
        }

        private static readonly Dictionary<Skills, string> _skillNames =
            Enum.GetValues<Skills>().ToDictionary(s => s, s => s.ToString());
        private static readonly HashSet<Skills> _activeSkillsSet = [];
        private static readonly List<Skills> _activeSkillsList = [];
        private static readonly Comparison<Skills> _tickOrderCmp = (a, b) => TickOrder(a).CompareTo(TickOrder(b));
        private static HashSet<Skills>? _freezeDisabledSkills;

        // AreaReaper and ChillOut depend on other skills' tick results, so they must tick last.
        private static int TickOrder(Skills s) => s == Skills.AreaReaper ? 2 : s == Skills.ChillOut ? 1 : 0;

        private static HashSet<Skills> BuildFreezeDisabledSkills()
        {
            var set = new HashSet<Skills>();
            foreach (var s in SkillData.Skills)
                if (SkillsInfo.GetValue<bool>(s.Skill, "disableOnFreezeTime"))
                    set.Add(s.Skill);
            return set;
        }

        public static void InvalidateFreezeDisabledCache() => _freezeDisabledSkills = null;

        private const double stallThresholdMs = 100.0;
        private static long lastTickTimestamp;

        private static void ReportStall()
        {
            if (!PerfLog.Enabled)
            {
                lastTickTimestamp = 0;
                return;
            }

            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            long previous = lastTickTimestamp;
            lastTickTimestamp = now;

            if (previous == 0) return;

            double gapMs = (now - previous) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (gapMs >= stallThresholdMs && !PlayerManager.IsServerIdle())
            {
                var (tracked, owners) = EntityManager.GetStatistics();
                PerfLog.Info($"STALL gap={gapMs:F2}ms tick={SkillUtils.Tick} tracked={tracked} owners={owners}{PerfContext()}");
            }
        }

        public static string PerfContext()
        {
            try
            {
                int players = 0, alive = 0, bots = 0;
                foreach (var player in PlayerManager.GetTickPlayers())
                {
                    if (player == null || !player.IsValid || player.IsHLTV) continue;
                    if (player.Team != CsTeam.Terrorist && player.Team != CsTeam.CounterTerrorist) continue;

                    players++;
                    if (player.IsBot) bots++;
                    if (player.PawnIsAlive) alive++;
                }

                var gameRules = jRandomSkills.Instance?.GameRules;
                int round = gameRules == null || gameRules.Handle == IntPtr.Zero ? -1 : gameRules.TotalRoundsPlayed;

                return $" players={players} alive={alive} bots={bots} skills={_activeSkillsList.Count} round={round}";
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void OnTick()
        {
            SkillUtils.BeginFrame();
            try { OnTickCore(); }
            finally { SkillUtils.EndFrame(); }
        }

        private static void OnTickCore()
        {
            ReportStall();
            CheckSetSkillOverdue();
            NoRecoil.RestoreSpread();

            long perfStart = PerfLog.Start();
            lock (setLock)
            {
                _activeSkillsSet.Clear();
                _activeSkillsList.Clear();
                foreach (var p in Instance.SkillPlayer)
                {
                    if (p.IsDrawing) continue;
                    if (_activeSkillsSet.Add(p.Skill))
                        _activeSkillsList.Add(p.Skill);
                }

                _activeSkillsList.Sort(_tickOrderCmp);
                DetectJumps();

                bool freeze = SkillUtils.IsFreezeTime();
                _freezeDisabledSkills ??= BuildFreezeDisabledSkills();

                foreach (var skill in _activeSkillsList)
                {
                    if (freeze && _freezeDisabledSkills.Contains(skill)) continue;
                    try
                    {
                        Instance.SkillAction(_skillNames[skill], "OnTick");
                    }
                    catch (Exception ex)
                    {
                        // Without this one throwing skill cancels every later skill's tick, every frame.
                        // Logged once per skill per round; at 64 ticks a repeat would flood the console.
                        if (tickFailuresLogged.Add(skill))
                        {
                            var inner = ex.InnerException ?? ex;
                            string where = inner.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains(" in "))?.Trim() ?? "";
                            Server.PrintToConsole($"[jRandomSkills] {skill}.OnTick failed: {inner.Message} {where}");
                            Debug.WriteToDebug($"{skill}.OnTick failed: {inner.Message} {where}", DebugCategory.Core);
                        }
                    }
                }
            }
            PerfLog.Sample("OnTick(skills)", perfStart);
        }

        public static void RegisterConnectedPlayers()
        {
            List<CCSPlayerController> players;
            try { players = Utilities.GetPlayers(); }
            catch (NativeException) { return; }

            foreach (var player in players)
                if (player != null && player.IsValid && !player.IsHLTV)
                    OnPlayerConnectedBot(player.Slot);
        }

        private static void OnPlayerConnectedBot(int playerSlot)
        {
            lock (setLock)
            {
                PlayerManager.ResetKeyCache();
                var player = Utilities.GetPlayerFromSlot(playerSlot);
                if (player == null || !player.IsValid) return;

                if (player.IsBot && !Config.LoadedConfig.EnableBotSkills)
                    return;

                foreach (var stale in PlayerManager.RemoveStale(player.Key(), player.Key()))
                    Debug.WriteToDebug($"Player slot {player.Key()} reused: dropped stale entry of {stale.PlayerName} (skill {stale.Skill}).", DebugCategory.Core);

                if (PlayerManager.GetPlayer(player) != null)
                    return;

                var playerInfo = new jSkill_PlayerInfo
                {
                    IsBot = player.IsBot,
                    PlayerName = player.PlayerName,
                    PlayerIndex = player.Key(),
                    PlayerKey = player.Key(),
                    Skill = Skills.None,
                    SpecialSkill = Skills.None,
                    IsDrawing = false,
                    SkillChance = 1,
                    PrintHTML = null,
                    HideHUD = int.MinValue,
                    SkillUsed = false,
                };

                UpdateSkillHudExpired(playerInfo, Skills.None);

                PlayerManager.Register(playerInfo);
            }
        }

        private static HookResult PlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo info)
        {
            lock (setLock)
            {
                var player = PlayerManager.GetPlayerEvent(@event.Userid);
                if (player == null || !player.IsValid) return HookResult.Continue;

                Localization.PreResolveLanguage(player);

                string welcomeMsg = player.GetTranslationWithoutIlliterate("welcome_message", "welcome");
                foreach (string line in welcomeMsg.Split("\n"))
                    player.PrintToChat($" {ChatColors.Green}" + line.Replace("{PLAYER}", $" {ChatColors.Red}\u202A{player.PlayerName}\u202C{ChatColors.Green}", StringComparison.OrdinalIgnoreCase)
                                            .Replace("{SERVER_NAME}", $" {ChatColors.Red}{SkillUtils.CvarString("hostname", "Default Server")}{ChatColors.Green}", StringComparison.OrdinalIgnoreCase)
                                            .Replace("{VERSION}", $" {ChatColors.Red}v{Instance.ModuleVersion}{ChatColors.Green}", StringComparison.OrdinalIgnoreCase)
                                            .Replace("{SKILLS_COUNT}", $" {ChatColors.Red}{SkillData.Skills.Count - 1}{ChatColors.Green}", StringComparison.OrdinalIgnoreCase)
                                            .Replace("{AUTHOR1}", $" {ChatColors.Red}Jakub Bartosik (D3X){ChatColors.Green} ({ChatColors.Red}https://github.com/jakubbartosik/dRandomSkills{ChatColors.Green})", StringComparison.OrdinalIgnoreCase)
                                            .Replace("{AUTHOR2}", $" {ChatColors.Red}Juzlus{ChatColors.Green} ({ChatColors.Red}https://github.com/Juzlus/jRandomSkills{ChatColors.Green})", StringComparison.OrdinalIgnoreCase));
                return HookResult.Continue;
            }
        }

        private static HookResult PlayerDisconnect(EventPlayerDisconnect @event, GameEventInfo info)
        {
            lock (setLock)
            {
                PlayerManager.ResetKeyCache();
                if (@event.Userid is { IsValid: true } leaving)
                    PanoramaHud.Forget(leaving);

                var player = PlayerManager.GetPlayerEvent(@event.Userid);
                if (player == null || !player.IsValid) return HookResult.Continue;

                var skillPlayer = PlayerManager.GetPlayer(player);
                if (skillPlayer == null) return HookResult.Continue;

                Instance.SkillAction(skillPlayer.Skill.ToString(), "DisableSkill", [player]);

                uint leavingKey = player.Key();

                ReleaseCursesTargeting(leavingKey);

                foreach (var skill in SkillData.Skills)
                    Instance.SkillAction(skill.Skill.ToString(), "PlayerDisconnect", [leavingKey]);

                SkillUtils.ClearCursesFor(leavingKey);
                SkillUtils.ForgetHealthBeforeHit(leavingKey);
                SkillUtils.ForgetFollowedProp(leavingKey);
                SkillUtils.ForgetGrenadeThrow(leavingKey);
                SkillUtils.ForgetSkillGrenade(leavingKey);
                SkillSounds.ForgetBlocked(leavingKey);
                SkillUtils.InvalidateHiddenCache(leavingKey);
                playersSkills.TryRemove(leavingKey, out _);

                PlayerManager.UnregisterPlayer(player.Key());
                EntityManager.DestroyPlayerEntities(player.Key());
                SkillUtils.ClearHudSuppression(player.Key());
                PlayerCamera.Forget(player.Key());
                StatusCards.Forget(player.Key());
                ObserverSync.Forget(player.Key());

                return HookResult.Continue;
            }
        }

        private static HookResult PlayerSpawned(EventPlayerSpawned @event, GameEventInfo info)
        {
            lock (setLock)
            {
                var player = PlayerManager.GetPlayerEvent(@event.Userid);
                if (player == null || !player.IsValid) return HookResult.Continue;

                var skillPlayer = PlayerManager.GetPlayer(player);
                if (skillPlayer == null) return HookResult.Continue;

                if (setSkillTimer != null)
                {
                    skillPlayer.IsDrawing = true;
                    return HookResult.Continue;
                }

                skillPlayer.IsDrawing = false;
                uint key = player.Key();
                Server.NextFrame(() => GiveSpawnSkill(key));
                return HookResult.Continue;
            }
        }

        private static void GiveSpawnSkill(uint key)
        {
            lock (setLock)
            {
                var player = PlayerManager.GetController(key);
                if (player == null || !player.IsValid || !player.IsAlive() || setSkillTimer != null) return;

                var skillPlayer = PlayerManager.GetPlayer(player);
                if (Instance?.GameRules?.WarmupPeriod == false && skillPlayer is { Skill: Skills.None, SpecialSkill: Skills.None })
                    SetRandomSkill(player);
            }
        }

        public static void RestorePlayer(CCSPlayerController? player)
        {
            if (player == null || !player.IsValid) return;

            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid) return;

            SkillUtils.ClearHudSuppression(player.Key());
            PlayerCamera.Forget(player.Key());
            ObserverSync.Forget(player.Key());

            pawn.HideHUD = (uint)(pawn.HideHUD & ~(1 << 8));
            SkillUtils.ForceStateChanged(pawn, "CBasePlayerPawn", "m_iHideHUD");

            player.ReplicateConVar("sv_disable_radar", "0");

            if (SkillsInfo.GetValue<bool>(Skills.Magnifier, "active") && player.DesiredFOV == SkillsInfo.GetValue<uint>(Skills.Magnifier, "customFOV"))
            {
                player.DesiredFOV = playersCustomFOV.TryGetValue(player.Key(), out uint fov) ? fov : 0;
                NetStateFast.Changed(player, "CBasePlayerController", "m_iDesiredFOV");
            }
        }

        private static HookResult PlayerDeathPre(EventPlayerDeath @event, GameEventInfo info)
        {
            try
            {
                var victim = @event.Userid;
                if (victim == null || !victim.IsValid) return HookResult.Continue;

                Ninja.RevealOnDeath(victim.Key());
                Ghost.RevealOnDeath(victim.Key());
                C4Camouflage.RevealOnDeath(victim.Key());

                if (!SkillUtils.TryConsumeKillCredit(victim.Key(), out uint attackerKey, out string? weapon, out bool native))
                    return HookResult.Continue;

                var attacker = PlayerManager.GetController(attackerKey);
                if (attacker == null || !attacker.IsValid || attacker.Key() == victim.Key())
                    return HookResult.Continue;

                if (!string.IsNullOrEmpty(weapon))
                    @event.Weapon = weapon;
                else if (native && @event.Weapon == "worldent")
                    @event.Weapon = "world";

                if (native && @event.Attacker?.Key() == attacker.Key())
                    return HookResult.Continue;

                @event.Attacker = attacker;

                var matchStats = attacker.ActionTrackingServices?.MatchStats;
                if (matchStats != null)
                {
                    matchStats.Kills++;
                    NetStateFast.Changed(attacker, "CCSPlayerController", "m_pActionTrackingServices");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteToDebug($"PlayerDeathPre kill credit failed: {ex.Message}");
            }

            return HookResult.Continue;
        }

        private static HookResult PlayerDeath(EventPlayerDeath @event, GameEventInfo info)
        {
            long perfStart = PerfLog.Start();
            var result = PlayerDeathCore(@event, info);
            PerfLog.End("PlayerDeath total", perfStart, 2.0);
            return result;
        }

        private static HookResult PlayerDeathCore(EventPlayerDeath @event, GameEventInfo info)
        {
            lock (setLock)
            {
                DispatchToActiveSkills("PlayerDeath", @event);

                var victim = PlayerManager.GetPlayerEvent(@event.Userid);
                if (victim != null && victim.IsValid) StatusCards.Forget(victim.Key());
                if (victim == null) return HookResult.Continue;

                var playerInfo = PlayerManager.GetPlayer(victim);
                if (playerInfo == null || playerInfo.IsDrawing) return HookResult.Continue;
                Instance.SkillAction(playerInfo.Skill.ToString(), "DisableSkill", [victim]);

                var attacker = PlayerManager.GetPlayerEvent(@event.Attacker);
                if (attacker == null || victim == attacker) return HookResult.Continue;

                if (Config.LoadedConfig.KillerSkillChatInfo)
                {
                    var attackerInfo = PlayerManager.GetPlayer(attacker);
                    if (attackerInfo != null)
                    {
                        var skillData = SkillData.Skills.FirstOrDefault(s => s.Skill == attackerInfo.Skill);
                        var specialSkillData = SkillData.Skills.FirstOrDefault(s => s.Skill == attackerInfo.SpecialSkill);
                        if (skillData == null || specialSkillData == null) return HookResult.Continue;
                        string skillDesc = victim.GetSkillDescription(skillData.Skill);

                        SkillUtils.PrintToChat(victim,
                            $"{ChatColors.DarkRed}{(attackerInfo.SpecialSkill == Skills.None ? victim.GetSkillName(skillData.Skill) : $"{victim.GetSkillName(specialSkillData.Skill)} -> {victim.GetSkillName(skillData.Skill)}")}{ChatColors.Lime} - {skillDesc}",
                            title: $"{victim.GetTranslationWithoutIlliterate("enemy_skill")} {ChatColors.DarkRed}\u202A{attacker.PlayerName}\u202C{ChatColors.Lime}");
                    }
                }
                return HookResult.Continue;
            }
        }

        private static string? skillButtonSource;
        private static PlayerButtons skillButtonCached;
        private static bool skillButtonValid;

        private static bool TryGetSkillButton(out PlayerButtons skillButton)
        {
            string? button = Config.LoadedConfig.AlternativeSkillButton;
            if (!ReferenceEquals(button, skillButtonSource))
            {
                skillButtonSource = button;
                skillButtonValid = false;
                if (!string.IsNullOrEmpty(button) && button.Length >= 2)
                {
                    string buttonName = $"{char.ToUpperInvariant(button[0])}{button[1..].ToLowerInvariant()}";
                    skillButtonValid = Enum.TryParse(buttonName, out skillButtonCached);
                }
            }

            skillButton = skillButtonCached;
            return skillButtonValid;
        }

        private static void CheckUseSkill(CCSPlayerController player, PlayerButtons pressed, PlayerButtons released)
        {
            SkillUtils.BeginFrame();
            try { CheckUseSkillCore(player, pressed, released); }
            finally { SkillUtils.EndFrame(); }
        }

        private static void CheckUseSkillCore(CCSPlayerController player, PlayerButtons pressed, PlayerButtons released)
        {
            if (!TryGetSkillButton(out var skillButton) || (pressed & skillButton) == 0) return;
            if (player == null || !player.IsValid || !player.IsAlive()) return;

            lock (setLock)
            {
                if (SkillUtils.HasMenu(player)) return;

                var playerInfo = PlayerManager.GetPlayer(player);
                if (playerInfo == null || playerInfo.IsDrawing) return;

                if (SkillsInfo.GetValue<bool>(playerInfo.Skill, "disableOnFreezeTime") && SkillUtils.IsFreezeTime())
                    return;

                if (skillButton == PlayerButtons.Use)
                {
                    var pawn = player.PlayerPawn.Value;
                    if (pawn == null || !pawn.IsValid) return;
                    if (pawn.AbsOrigin == null || pawn.AbsRotation == null) return;

                    if (pawn.IsDefusing) return;
                    if (IsAimingAtPlantedBomb(player, pawn)) return;

                    Vector eyePos = new(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z + pawn.ViewOffset.Z);
                    Vector endPos = eyePos + SkillUtils.GetForwardVector(pawn.EyeAngles) * 80;

                    ulong mask = (ulong)Masks.SolidBrushOnly | (ulong)(Contents.Player | Contents.Npc);
                    ulong contents = 0;
                    var result = RayTrace.TraceShape(player, eyePos, endPos, mask, contents);

                    if (result.HasValue && result.Value.DidHit)
                    {
                        var entity = Activator.CreateInstance(typeof(CBaseEntity), result.Value.HitEntity) as CBaseEntity;
                        if (entity == null || !entity.IsValid) return;

                        string designer = entity.DesignerName;

                        if (designer.Contains("door"))
                        {
                            if (playerInfo.Skill == Skills.ThirdEye && !ThirdEye.IsOrginalCamera(player))
                                SkillUtils.ToogleDoor(entity, pawn);
                            return;
                        }

                        if (designer == "planted_c4" && player.Team == CsTeam.CounterTerrorist) return;

                        if (designer.Contains("button") || designer.Contains("weapon") || designer.Contains("blocker")) return;
                    }
                }

                Debug.WriteToDebug($"Player {player.PlayerName} used the skill: {playerInfo.Skill} by PlayerButtons: {pressed}", DebugCategory.Skill);
                Instance.SkillAction(playerInfo.Skill.ToString(), "UseSkill", [player]);
            }
        }

        private const float BombBlockRange = 100f;
        private const float BombBlockCos = 0.7071f;

        private static bool IsAimingAtPlantedBomb(CCSPlayerController player, CCSPlayerPawn pawn)
        {
            if (player.Team != CsTeam.CounterTerrorist) return false;
            if (pawn.AbsOrigin == null) return false;

            foreach (var bomb in Utilities.FindAllEntitiesByDesignerName<CPlantedC4>("planted_c4"))
            {
                if (bomb == null || !bomb.IsValid || bomb.AbsOrigin == null) continue;
                if (!bomb.BombTicking || bomb.BombDefused) continue;

                float dx = bomb.AbsOrigin.X - pawn.AbsOrigin.X;
                float dy = bomb.AbsOrigin.Y - pawn.AbsOrigin.Y;
                float dz = bomb.AbsOrigin.Z - (pawn.AbsOrigin.Z + pawn.ViewOffset.Z);

                float distance = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                if (distance > BombBlockRange || distance <= 0.01f) continue;

                var forward = SkillUtils.GetForwardVector(pawn.EyeAngles);
                float dot = (forward.X * dx + forward.Y * dy + forward.Z * dz) / distance;

                if (dot >= BombBlockCos) return true;
            }

            return false;
        }

        private static HookResult BulletImpact(EventBulletImpact @event, GameEventInfo info)
        {
            lock (setLock)
            {
                DispatchToActiveSkills("BulletImpact", @event);
                return HookResult.Continue;
            }
        }

        private static readonly Dictionary<uint, jSkill_SkillInfo> nextRoundPicks = [];

        public static void UpdateSkillHUD(CCSPlayerController? player, jSkill_PlayerInfo? skillPlayer, string? headerLine, string? centerLine, string? extraLine, bool isDescription, string? descriptionLine = null)
        {
            lock (setLock)
            {
                if (player == null || !player.IsValid) return;

                if (Illiterate.CheckIlliterateSkill(player))
                {
                    centerLine = Illiterate.GetRandomText(centerLine);
                    extraLine = Illiterate.GetRandomText(extraLine);
                    descriptionLine = Illiterate.GetRandomText(descriptionLine);
                }

                if (PanoramaHud.Active(player))
                {
                    PanoramaHud.ShowSkill(player, skillPlayer, headerLine, centerLine, extraLine, isDescription, descriptionLine);
                    return;
                }

                var config = Config.LoadedConfig.HtmlHudCustomisation;

                var cache = skillPlayer?.HudCache;
                if (cache != null
                    && cache.Content != null
                    && cache.PlayerKey == player.Key()
                    && ReferenceEquals(cache.Config, config)
                    && cache.IsDescription == isDescription
                    && string.Equals(cache.Header, headerLine, StringComparison.Ordinal)
                    && string.Equals(cache.Center, centerLine, StringComparison.Ordinal)
                    && string.Equals(cache.Extra, extraLine, StringComparison.Ordinal)
                    && string.Equals(cache.Description, descriptionLine, StringComparison.Ordinal))
                {
                    player.PrintToCenterHtml(cache.Content);
                    return;
                }

                var emptySymbol = $"<font class='fontSize-{(string.IsNullOrEmpty(headerLine) || string.IsNullOrEmpty(config.HeaderLineSize) ? "l" : "ml")}'> </font>";
                var emptySymbol2 = $"<font class='fontSize-ml'> </font>";

                string infoLine = string.IsNullOrEmpty(headerLine) || string.IsNullOrEmpty(config.HeaderLineSize)
                    ? ""
                    : $"<font class='fontWeight-Bold fontSize-{config.HeaderLineSize}' color='{config.HeaderLineColor}'>{headerLine}:</font><br>";

                string skillLine = $"{emptySymbol2}<font class='fontWeight-Bold fontSize-{config.SkillLineSize}'>{centerLine}</font>{emptySymbol2}";

                var extraLineSize = isDescription ? config.SkillDescriptionLineSize : config.InfoLineSize;
                string remainingLine = string.IsNullOrWhiteSpace(extraLine) || string.IsNullOrEmpty(extraLineSize)
                    ? ""
                    : $"<br>{emptySymbol}<font class='fontSize-{extraLineSize}' color='{(isDescription ? config.SkillDescriptionLineColor : config.InfoLineColor)}'>{extraLine}</font>{emptySymbol}";

                if (!isDescription && !string.IsNullOrWhiteSpace(descriptionLine) && !string.IsNullOrEmpty(config.SkillDescriptionLineSize))
                    remainingLine = $"<br>{emptySymbol}<font class='fontSize-{config.SkillDescriptionLineSize}' color='{config.SkillDescriptionLineColor}'>{descriptionLine}</font>{emptySymbol}" + remainingLine;

                var hudContent = "<jRS/>" + infoLine + skillLine + remainingLine;

                if (skillPlayer != null)
                {
                    cache ??= skillPlayer.HudCache = new HudCacheEntry();
                    cache.PlayerKey = player.Key();
                    cache.Config = config;
                    cache.Header = headerLine;
                    cache.Center = centerLine;
                    cache.Extra = extraLine;
                    cache.Description = descriptionLine;
                    cache.IsDescription = isDescription;
                    cache.Content = hudContent;
                }

                player.PrintToCenterHtml(hudContent);
            }
        }
    }
}
