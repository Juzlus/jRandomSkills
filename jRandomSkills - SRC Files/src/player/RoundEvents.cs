using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.UserMessages;
using CounterStrikeSharp.API.Modules.Utils;
using src.player.skills;
using src.utils;
using System.Collections.Concurrent;
using static CounterStrikeSharp.API.Core.Listeners;
using static src.jRandomSkills;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace src.player
{
    public static partial class Event
    {
        private static bool IsVip(CCSPlayerController? player)
        {
            if (player == null || !player.IsValid || player.IsBot) return false;

            string flag = Config.LoadedConfig.VIPFlag;
            if (string.IsNullOrWhiteSpace(flag)) return false;

            return HasPermission(player, flag);
        }

        private static bool HasPermission(CCSPlayerController player, string permission)
        {
            try
            {
                return AdminManager.PlayerHasPermissions(player, permission);
            }
            catch
            {
                return false;
            }
        }

        private static jSkill_SkillInfo ChooseSkillByRarityAndMax(List<jSkill_SkillInfo> candidates, Dictionary<Skills, int> assignmentCounts, Config.GameModes gameMode, bool vip)
        {
            if (candidates == null || candidates.Count == 0) return noneSkill;

            bool ignoreMax = gameMode == Config.GameModes.SameSkills || gameMode == Config.GameModes.TeamSkills;

            const int attempts = 6;
            var filtered = new List<jSkill_SkillInfo>(candidates.Count);

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                var (roll, rolled) = RarityManager.RollRarity(vip);
                string rolledName = rolled.ToString();

                filtered.Clear();
                foreach (var s in candidates)
                {
                    if (s == null) continue;
                    var def = SkillsInfo.GetSkillConfig(s.Skill);
                    if (def == null) continue;

                    if (!string.Equals(def.Rarity ?? string.Empty, rolledName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!ignoreMax && def.MaxPerServer >= 0)
                    {
                        int current = assignmentCounts.TryGetValue(s.Skill, out var c) ? c : 0;
                        if (current >= def.MaxPerServer) continue;
                    }

                    filtered.Add(s);
                }

                if (filtered.Count > 0)
                    return filtered[Random.Shared.Next(filtered.Count)];
            }

            var fallback = candidates.Where(s =>
            {
                var def = SkillsInfo.GetSkillConfig(s.Skill);
                if (def == null) return true;
                if (ignoreMax) return true;
                if (def.MaxPerServer < 0) return true;
                int current = assignmentCounts.TryGetValue(s.Skill, out var c) ? c : 0;
                return current < def.MaxPerServer;
            }).ToList();

            if (fallback.Count > 0)
                return fallback[Random.Shared.Next(fallback.Count)];

            return candidates[Random.Shared.Next(candidates.Count)];
        }

        private static HookResult RoundStart(EventRoundStart @event, GameEventInfo info)
        {
            lock (setLock)
            {
                bool isWarmup = IsWarmupPeriod();
                isTransmitRegistered = false;
                setSkillRetries = 0;
                setSkillRanThisRound = false;
                setSkillDueAt = DateTime.MaxValue;
                PlayerManager.ResetBombPlanted();
                PanoramaHud.OnRoundStart();
                PanoramaHud.HideReports();
                SkillDamage.Clear();
                SkillUtils.ClearKillCredits();
                SkillUtils.ClearSkillGrenades();
                StatusCards.Clear();
                SkillUtils.ClearCurses();
                CurseSounds.Clear();
                SafeTimer.Add(.1f, () => DisableAll(), CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

                foreach (var player in Utilities.GetPlayers().Where(p => p != null && p.IsValid && !p.IsHLTV && InPlayingTeam(p)))
                {
                    var skillPlayer = PlayerManager.GetPlayer(player);
                    if (skillPlayer == null) continue;
                    skillPlayer.IsDrawing = !isWarmup;
                    skillPlayer.PrintHTML = null;
                }

                Instance.RemoveListener<CheckTransmit>(CheckTransmit);
                int freezetime = SkillUtils.CvarValue("mp_freezetime", 0);
                float introDelay = IsTeamIntroPeriod() ? Math.Max(SkillUtils.CvarValue("mp_team_intro_time", 0f), 0f) : 0f;
                freezeTimeEnd = DateTime.Now.AddSeconds(freezetime + introDelay);

                SafeTimer.Kill(setSkillTimer);

                if (isWarmup)
                {
                    setSkillTimer = SafeTimer.Add(1f, SetSkill, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                    Debug.WriteToDebug("RoundStart: warmup, SetSkill scheduled in 1.00s.", DebugCategory.Round);
                    return HookResult.Continue;
                }

                const float settleDelay = .3f;
                float window = Math.Max(freezetime - Config.LoadedConfig.SkillTimeBeforeStart, 0);
                float spin = PanoramaHud.Enabled ? PanoramaHud.WheelSeconds(window) : 0f;
                float timeToDraw = introDelay + settleDelay;
                if (introDelay > 0f) HideDrawing(introDelay);
                if (!Config.LoadedConfig.SkillWheel.Enabled)
                    HideDrawing(timeToDraw + settleDelay);
                else if (spin > 0f && (Config.GameModes)Config.LoadedConfig.GameMode != Config.GameModes.Debug)
                {
                    HideDrawing(timeToDraw);
                    SafeTimer.Add(timeToDraw, () => SpinWheels(spin), CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                    timeToDraw += PanoramaHud.WheelLeadSeconds + spin;
                }
                else
                    timeToDraw += window;

                setSkillTimer = SafeTimer.Add(timeToDraw, SetSkill, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                setSkillDueAt = DateTime.Now.AddSeconds(timeToDraw);
                Debug.WriteToDebug($"RoundStart: SetSkill scheduled in {timeToDraw:F2}s (freezetime={freezetime}, intro={introDelay:F1}, timer={(setSkillTimer == null ? "null" : "ok")}).", DebugCategory.Round);
                return HookResult.Continue;
            }
        }

        private static void HideDrawing(float seconds)
        {
            foreach (var skillPlayer in Instance.SkillPlayer)
                skillPlayer.HudSuppressedUntil = DateTime.Now.AddSeconds(seconds);
        }

        private static void SpinWheels(float seconds)
        {
            lock (setLock)
            {
                if (setSkillRanThisRound || IsWarmupPeriod()) return;

                var gameMode = (Config.GameModes)Config.LoadedConfig.GameMode;
                if (gameMode is Config.GameModes.TeamSkills or Config.GameModes.SameSkills)
                    RollSharedSkills();
                else
                    CompletePicks(gameMode);

                foreach (var player in ValidPlayers())
                {
                    if (player.IsBot || !player.IsAlive() || PlayerManager.GetPlayer(player)?.IsDrawing != true) continue;

                    var pick = gameMode switch
                    {
                        Config.GameModes.TeamSkills => player.Team == CsTeam.Terrorist ? tSkill : ctSkill,
                        Config.GameModes.SameSkills => allSkill,
                        _ => nextRoundPicks.GetValueOrDefault(player.Key())
                    };
                    bool lucky = gameMode is Config.GameModes.Normal or Config.GameModes.NoRepeat or Config.GameModes.FullRandom && RarityManager.VipIsLuckier && IsVip(player);
                    if (pick != null) PanoramaHud.StartWheel(player, pick.Skill, seconds, lucky);
                }
            }
        }

        private static void CompletePicks(Config.GameModes gameMode)
        {
            var validPlayers = ValidPlayers();
            var assignmentCounts = AssignmentCounts();
            PickContext? context = null;

            foreach (var player in validPlayers)
            {
                var skillPlayer = PlayerManager.GetPlayer(player);
                if (skillPlayer == null || player.PlayerPawn.Value == null || !player.PlayerPawn.IsValid) continue;

                if (!nextRoundPicks.TryGetValue(player.Key(), out var pick) || !IsPickStillValid(pick, player, validPlayers, assignmentCounts))
                {
                    context ??= BuildPickContext(validPlayers);
                    nextRoundPicks[player.Key()] = pick = PickSkillForPlayer(player, skillPlayer, context, assignmentCounts, gameMode);
                }

                if (pick.Skill != Skills.None)
                    assignmentCounts[pick.Skill] = assignmentCounts.GetValueOrDefault(pick.Skill) + 1;
            }
        }

        private static List<CCSPlayerController> ValidPlayers() =>
            [.. Utilities.GetPlayers().Where(p => p != null && p.IsValid && !p.IsHLTV && InPlayingTeam(p))];

        private static Dictionary<Skills, int> AssignmentCounts()
        {
            Dictionary<Skills, int> counts = [];
            foreach (var skillPlayer in Instance.SkillPlayer)
                if (skillPlayer != null) counts[skillPlayer.Skill] = counts.GetValueOrDefault(skillPlayer.Skill) + 1;
            return counts;
        }

        private static bool sharedSkillsRolled;

        private static void RollSharedSkills()
        {
            if (sharedSkillsRolled) return;
            sharedSkillsRolled = true;

            if (Config.LoadedConfig.GameMode == (int)Config.GameModes.TeamSkills)
            {
                List<jSkill_SkillInfo> tSkills = [.. SkillData.Skills];
                tSkills.RemoveAll(s => s.Skill == tSkill.Skill || s.Skill == Skills.None || counterterroristSkills.Any(s2 => s2.Name == s.Skill.ToString()));
                tSkill = tSkills.Count == 0 ? noneSkill : tSkills[Instance.Random.Next(tSkills.Count)];

                List<jSkill_SkillInfo> ctSkills = [.. SkillData.Skills];
                ctSkills.RemoveAll(s => s.Skill == ctSkill.Skill || s.Skill == Skills.None || terroristSkills.Any(s2 => s2.Name == s.Skill.ToString()));
                ctSkill = ctSkills.Count == 0 ? noneSkill : ctSkills[Instance.Random.Next(ctSkills.Count)];
            }
            else if (Config.LoadedConfig.GameMode == (int)Config.GameModes.SameSkills)
            {
                List<jSkill_SkillInfo> allSkills = [.. SkillData.Skills];
                allSkills.RemoveAll(s => s.Skill == allSkill.Skill || s.Skill == Skills.None || !allTeamsSkills.Any(s2 => s2.Name == s.Skill.ToString()));
                allSkill = allSkills.Count == 0 ? noneSkill : allSkills[Instance.Random.Next(allSkills.Count)];
            }
        }

        private static float SecondsUntilLive() => Math.Max((float)(freezeTimeEnd - DateTime.Now).TotalSeconds, 0f) + .1f;

        private static HookResult RoundFreezeEnd(EventRoundFreezeEnd @event, GameEventInfo info)
        {
            RunOverdueSetSkill("before freeze end");
            return HookResult.Continue;
        }

        private static void CheckSetSkillOverdue()
        {
            if (SkillUtils.Tick % 8 != 0) return;
            RunOverdueSetSkill("on time");
        }

        private static void RunOverdueSetSkill(string when)
        {
            lock (setLock)
            {
                if (setSkillRanThisRound || setSkillDueAt == DateTime.MaxValue || DateTime.Now < setSkillDueAt.AddSeconds(.5) || IsWarmupPeriod())
                    return;

                Debug.WriteToDebug($"SetSkill did not run {when} (timer={(setSkillTimer == null ? "null" : "pending")}, due {(DateTime.Now - setSkillDueAt).TotalSeconds:F2}s ago, retries={setSkillRetries}); running now.", DebugCategory.Skill);
                SafeTimer.Kill(setSkillTimer);
                setSkillTimer = null;
            }

            SetSkill();
        }

        private static void DisableAll()
        {
            long perfStart = PerfLog.Start();
            DisableAllCore();
            PerfLog.End("DisableAll total", perfStart, 2.0);
        }

        private static void DisableAllCore()
        {
            lock (setLock)
            {
                // Re-register CheckTransmit so the dying-entity filter covers the kills below.
                EnableTransmit();

                Fortnite.skillInThisRound = false;
                SkillUtils.ClearHiddenCache();
                PlayerCamera.Clear();
                EntityManager.DestroyAllTracked();
                PlayerAura.Clear();

                foreach (var player in Utilities.GetPlayers().Where(p => p != null && p.IsValid))
                {
                    if (player == null || !player.IsValid) continue;

                    var playerInfo = PlayerManager.GetPlayer(player);
                    if (playerInfo == null) continue;

                    ActiveSkillsThisRound.TryAdd(playerInfo.Skill.ToString(), 0);
                    SkillsUsedThisMap.TryAdd(playerInfo.Skill.ToString(), 0);
                    if (playerInfo.SpecialSkill != noneSkill.Skill)
                    {
                        ActiveSkillsThisRound.TryAdd(playerInfo.SpecialSkill.ToString(), 0);
                        SkillsUsedThisMap.TryAdd(playerInfo.SpecialSkill.ToString(), 0);
                    }

                    Instance.SkillAction(playerInfo.Skill.ToString(), "DisableSkill", [player]);

                    playerInfo.Skill = noneSkill.Skill;
                    playerInfo.SpecialSkill = noneSkill.Skill;
                    playerInfo.PrintHTML = null;
                    playerInfo.SkillChance = 1;
                    playerInfo.SkillUsed = false;

                    RestorePlayer(player);
                }

                // Reset every skill used so far on this map, not only the ones held this round: a skill
                // nobody drew now would otherwise never clear state left over from an earlier round.
                // Skills that never ran cannot hold state, so they stay out of the sweep.
                foreach (var skillName in SkillsUsedThisMap.Keys)
                    SafeNewRound(skillName);
                ActiveSkillsThisRound.Clear();
                tickFailuresLogged.Clear();
            }
        }

        private static void SafeNewRound(string skillName)
        {
            try
            {
                Instance.SkillAction(skillName, "NewRound");
            }
            catch (Exception ex)
            {
                Server.PrintToConsole($"[jRandomSkills] {skillName}.NewRound failed, cleanup continues: {(ex.InnerException ?? ex).Message}");
            }
        }

        public static void OnMapChange()
        {
            lock (setLock)
            {
                isTransmitRegistered = false;
                Instance.RemoveListener<CheckTransmit>(CheckTransmit);

                Fortnite.skillInThisRound = false;
                SkillUtils.ClearHealthBeforeHit();
                SkillDamage.Clear();
                PlayerManager.ResetBombCache();
                PanoramaHud.Reset();

                EntityManager.SuppressKills = true;
                try
                {
                    EntityManager.Clear();
                    PlayerAura.Clear();
                    foreach (var skill in SkillData.Skills)
                        SafeNewRound(skill.Skill.ToString());
                }
                finally
                {
                    EntityManager.SuppressKills = false;
                }

                ActiveSkillsThisRound.Clear();
                SkillsUsedThisMap.Clear();
                nextRoundPicks.Clear();

                SkillUtils.ClearAllHudSuppression();
                PlayerCamera.Clear();
                ObserverSync.Clear();
                SkillUtils.ForgetFaded();

                playersCustomFOV.Clear();
                playersSkills.Clear();
                staticSkills.Clear();
                src.command.Command.ClearNextSkill();

                ctSkill = noneSkill;
                tSkill = noneSkill;
                allSkill = noneSkill;

                PlayerManager.Clear();

                if (SkillUtils.Cvar("sv_legacy_jump") is { } legacyJump)
                {
                    originalLegacyJump ??= legacyJump.ValueAsString;
                    legacyJump.ValueAsString = "1";
                }
            }
        }

        private static string? originalLegacyJump;

        private static void RestoreLegacyJump()
        {
            if (originalLegacyJump == null) return;
            if (SkillUtils.Cvar("sv_legacy_jump") is { } legacyJump) legacyJump.ValueAsString = originalLegacyJump;
            originalLegacyJump = null;
        }

        private static HookResult RoundEnd(EventRoundEnd @event, GameEventInfo info)
        {
            Illiterate.Disable();
            DispatchToActiveSkills("RoundEnd");

            lock (setLock)
            {
                SafeTimer.Add(.5f, () =>
                {
                    SkillDamage.ShowAll();
                    if (!Config.LoadedConfig.SummaryAfterTheRound) return;

                    var _players = Utilities.GetPlayers().Where(p => p.IsValid && p.Team is CsTeam.CounterTerrorist or CsTeam.Terrorist).OrderBy(p => p.Team).ToList();

                    foreach (var player in Utilities.GetPlayers().Where(p => p.IsValid))
                    {
                        string skillsText = "";
                        foreach (var _player in _players)
                        {
                            var _playerSkill = PlayerManager.GetPlayer(_player);
                            if (_playerSkill == null) continue;

                            var skillInfo = SkillData.Skills.FirstOrDefault(s => s.Skill == _playerSkill.Skill);
                            var specialSkillInfo = SkillData.Skills.FirstOrDefault(s => s.Skill == _playerSkill.SpecialSkill);
                            if (skillInfo == null) continue;

                            skillsText += $" {ChatColors.DarkRed}\u202A{_player.PlayerName}\u202C{ChatColors.Lime}: {(_playerSkill.SpecialSkill == Skills.None || specialSkillInfo == null ? player.GetSkillName(skillInfo.Skill, _playerSkill.SkillChance) : $"{player.GetSkillName(specialSkillInfo.Skill)} -> {player.GetSkillName(skillInfo.Skill, _playerSkill.SkillChance)}")}\n";
                        }

                        if (string.IsNullOrEmpty(skillsText)) continue;

                        SkillUtils.PrintToChat(player, string.Empty, title: player.GetTranslationWithoutIlliterate("summary"), border: "t");
                        foreach (string text in skillsText.Split("\n"))
                            if (!string.IsNullOrEmpty(text))
                                SkillUtils.PrintToChat(player, text, title: player.GetTranslationWithoutIlliterate("teammate_skills"), border: "");
                        SkillUtils.PrintToChat(player, string.Empty, border: "b");
                    }
                }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

                // Before the optional disable below, so the "don't repeat the current skill"
                // exclusion still sees this round's skills.
                SafeTimer.Add(.6f, PrecomputeNextRoundSkills, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

                if (Config.LoadedConfig.DisableSkillsOnRoundEnd)
                {
                    isTransmitRegistered = false;
                    SafeTimer.Add(1f, () => DisableAll(), CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                    Instance.RemoveListener<CheckTransmit>(CheckTransmit);
                }
                return HookResult.Continue;
            }
        }

        private static void SetSkill()
        {
            long perfStart = PerfLog.Start();

            try
            {
                SetSkillCore();
            }
            catch (Exception ex)
            {
                Debug.WriteToDebug($"SetSkill threw: {ex}", DebugCategory.Skill);

                if (setSkillRetries < MaxSetSkillRetries)
                {
                    setSkillRetries++;
                    setSkillTimer = SafeTimer.Add(.5f, SetSkill, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                }
            }

            PerfLog.End("SetSkill total", perfStart, 2.0);
        }

        public sealed class PickContext
        {
            public required List<jSkill_SkillInfo> BaseList { get; init; }
            public required Dictionary<Skills, string> RequiredPermissions { get; init; }
            public required HashSet<Skills> NeedsTeammates { get; init; }
            public required HashSet<Skills> CtOnly { get; init; }
            public required HashSet<Skills> TOnly { get; init; }
            public required HashSet<Skills> PistolRoundBanned { get; init; }
            public required HashSet<Skills> MinPlayerBanned { get; init; }
            public required int TerroristCount { get; init; }
            public required int CounterTerroristCount { get; init; }
        }

        private static PickContext BuildPickContext(List<CCSPlayerController> validPlayers)
        {
            Dictionary<Skills, string> perms = [];
            foreach (var s in SkillData.Skills)
            {
                if (s == null || s.Skill == Skills.None) continue;
                string perm = SkillsInfo.GetValue<string>(s.Skill, "requiredPermission");
                if (!string.IsNullOrEmpty(perm)) perms[s.Skill] = perm;
            }

            return new PickContext
            {
                BaseList = [.. SkillData.Skills.Where(s => s != null && s.Skill != Skills.None)],
                RequiredPermissions = perms,
                NeedsTeammates = ToSkillSet(SkillsInfo.LoadedConfig.Where(s => s.NeedsTeammates).Select(s => s.Name)),
                CtOnly = ToSkillSet(counterterroristSkills.Select(s => s.Name)),
                TOnly = ToSkillSet(terroristSkills.Select(s => s.Name)),
                PistolRoundBanned = SkillUtils.IsPistolRound()
                    ? ToSkillSet(SkillsInfo.LoadedConfig.Where(s => s.DisableOnPistolRound).Select(s => s.Name))
                    : [],
                MinPlayerBanned = ToSkillSet(SkillsInfo.LoadedConfig.Where(s => s.MinPlayer > 0 && validPlayers.Count < s.MinPlayer).Select(s => s.Name)),
                TerroristCount = validPlayers.Count(p => p.Team == CsTeam.Terrorist),
                CounterTerroristCount = validPlayers.Count(p => p.Team == CsTeam.CounterTerrorist),
            };
        }

        private static HashSet<Skills> ToSkillSet(IEnumerable<string> names)
        {
            HashSet<Skills> set = [];
            foreach (var name in names)
                if (Enum.TryParse<Skills>(name, out var skill)) set.Add(skill);
            return set;
        }

        public static List<jSkill_SkillInfo> FilterCandidates(PickContext ctx, CsTeam team, bool isBot, Func<string, bool> hasPermission, Skills? current, Skills? special, HashSet<Skills>? history, Config.GameModes gameMode)
        {
            List<jSkill_SkillInfo> skillList = [.. ctx.BaseList];

            if (!isBot && ctx.RequiredPermissions.Count != 0)
                skillList.RemoveAll(s => ctx.RequiredPermissions.TryGetValue(s.Skill, out var perm) && !hasPermission(perm));

            if (gameMode != Config.GameModes.FullRandom)
                skillList.RemoveAll(s => s?.Skill == current || s?.Skill == special);

            int teamCount = team == CsTeam.Terrorist ? ctx.TerroristCount : ctx.CounterTerroristCount;
            if (teamCount == 1)
                skillList.RemoveAll(s => ctx.NeedsTeammates.Contains(s.Skill));

            if (team == CsTeam.Terrorist)
                skillList.RemoveAll(s => ctx.CtOnly.Contains(s.Skill));
            else
                skillList.RemoveAll(s => ctx.TOnly.Contains(s.Skill));

            if (ctx.PistolRoundBanned.Count != 0)
                skillList.RemoveAll(s => ctx.PistolRoundBanned.Contains(s.Skill));

            if (ctx.MinPlayerBanned.Count != 0)
                skillList.RemoveAll(s => ctx.MinPlayerBanned.Contains(s.Skill));

            if (gameMode == Config.GameModes.NoRepeat && history != null)
            {
                skillList.RemoveAll(s => history.Contains(s.Skill));
                if (skillList.Count == 0) history.Clear();
            }

            return skillList;
        }

        private static jSkill_SkillInfo PickSkillForPlayer(CCSPlayerController player, jSkill_PlayerInfo skillPlayer, PickContext ctx, Dictionary<Skills, int> assignmentCounts, Config.GameModes gameMode)
        {
            playersSkills.TryGetValue(player.Key(), out HashSet<Skills>? history);
            var skillList = FilterCandidates(ctx, player.Team, player.IsBot, perm => HasPermission(player, perm), skillPlayer?.Skill, skillPlayer?.SpecialSkill, history, gameMode);

            var randomSkill = skillList.Count == 0 ? noneSkill : ChooseSkillByRarityAndMax(skillList, assignmentCounts, gameMode, IsVip(player));

            if (gameMode == Config.GameModes.NoRepeat)
            {
                if (playersSkills.TryGetValue(player.Key(), out HashSet<Skills>? value))
                    value.Add(randomSkill.Skill);
                else
                    playersSkills.TryAdd(player.Key(), [randomSkill.Skill]);
            }

            return randomSkill;
        }

        private static bool IsPickStillValid(jSkill_SkillInfo pick, CCSPlayerController player, List<CCSPlayerController> validPlayers, Dictionary<Skills, int> assignmentCounts)
        {
            if (pick.Skill == Skills.None) return true;
            if (!SkillData.Skills.Any(s => s.Skill == pick.Skill)) return false;

            string name = SkillNames.Get(pick.Skill);
            if (player.Team == CsTeam.Terrorist && counterterroristSkills.Any(s => s.Name == name)) return false;
            if (player.Team == CsTeam.CounterTerrorist && terroristSkills.Any(s => s.Name == name)) return false;

            var def = SkillsInfo.GetSkillConfig(pick.Skill);
            if (def == null) return false;
            if (def.DisableOnPistolRound && SkillUtils.IsPistolRound()) return false;
            if (def.NeedsTeammates && validPlayers.Count(p => p.Team == player.Team) == 1) return false;
            if (def.MinPlayer > 0 && validPlayers.Count < def.MinPlayer) return false;
            if (def.MaxPerServer >= 0 && assignmentCounts.TryGetValue(pick.Skill, out var c) && c >= def.MaxPerServer) return false;

            return true;
        }

        // Runs at round end so the expensive skill selection is off the round-start hot path;
        // SetSkillCore then only applies the picks.
        private static void PrecomputeNextRoundSkills()
        {
            long perfStart = PerfLog.Start();
            lock (setLock)
            {
                nextRoundPicks.Clear();

                var gameMode = (Config.GameModes)Config.LoadedConfig.GameMode;
                if (gameMode is not (Config.GameModes.Normal or Config.GameModes.FullRandom or Config.GameModes.NoRepeat)) return;
                if (Instance?.GameRules == null || Instance.GameRules.WarmupPeriod == true) return;

                var validPlayers = ValidPlayers();

                var ctx = BuildPickContext(validPlayers);

                Dictionary<Skills, int> assignmentCounts = [];
                foreach (var player in validPlayers)
                {
                    var skillPlayer = PlayerManager.GetPlayer(player);
                    if (skillPlayer == null) continue;

                    try
                    {
                        var pick = PickSkillForPlayer(player, skillPlayer, ctx, assignmentCounts, gameMode);
                        nextRoundPicks[player.Key()] = pick;

                        if (pick.Skill != Skills.None)
                            assignmentCounts[pick.Skill] = assignmentCounts.TryGetValue(pick.Skill, out var c) ? c + 1 : 1;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteToDebug($"PrecomputeSkills failed for {skillPlayer.PlayerName}: {ex.Message}", DebugCategory.Skill);
                    }
                }
            }
            PerfLog.End("PrecomputeSkills total", perfStart, 2.0);
        }

        public static void UpdateSkillHudExpired(jSkill_PlayerInfo skillPlayer, Skills skill)
        {
            float globalHudExpired = Config.LoadedConfig.SkillHudDuration;
            float? skillHudExpired = SkillsInfo.GetValue<float?>(skill, "hudDuration");

            skillPlayer.SkillHudExpired =
                !skillHudExpired.HasValue ?
                    (globalHudExpired == -1 ? DateTime.MaxValue : DateTime.Now.AddSeconds(globalHudExpired))
                : skillHudExpired.Value == -1 ? DateTime.MaxValue
                : DateTime.Now.AddSeconds(skillHudExpired.Value);

            float globalDescriptionHudExpired = Config.LoadedConfig.SkillDescriptionDuration;
            float? skillDescriptionHudExpired = SkillsInfo.GetValue<float?>(skill, "descriptionHudDuration");

            skillPlayer.SkillDescriptionHudExpired =
                !skillDescriptionHudExpired.HasValue ?
                    (globalDescriptionHudExpired == -1 ? DateTime.MaxValue : DateTime.Now.AddSeconds(globalDescriptionHudExpired))
                : skillDescriptionHudExpired.Value == -1 ? DateTime.MaxValue
                : DateTime.Now.AddSeconds(skillDescriptionHudExpired.Value);
        }

        private static int CountConnectedPlayers()
        {
            try
            {
                return Utilities.GetPlayers().Count(p =>
                {
                    if (p == null || !p.IsValid || p.IsHLTV) return false;
                    var pawn = p.PlayerPawn?.Value;
                    return pawn != null && pawn.IsValid;
                });
            }
            catch { return 0; }
        }

        private static bool InPlayingTeam(CCSPlayerController player)
        {
            try { return player.Team is CsTeam.CounterTerrorist or CsTeam.Terrorist; }
            catch { return false; }
        }

        private static bool IsWarmupPeriod()
        {
            try
            {
                var gameRules = Instance?.GameRules;
                if (gameRules == null || gameRules.Handle == IntPtr.Zero) return true;
                return gameRules.WarmupPeriod;
            }
            catch { return true; }
        }

        private static bool IsTeamIntroPeriod()
        {
            try
            {
                var gameRules = Instance?.GameRules;
                if (gameRules == null || gameRules.Handle == IntPtr.Zero) return false;
                return gameRules.TeamIntroPeriod;
            }
            catch { return false; }
        }

        private static void SetSkillCore()
        {
            setSkillTimer = null;
            lock (setLock)
            {
                if (Instance == null) return;

                // GameRules null = not ready; keep polling so skills land right after warmup ends.
                if (IsWarmupPeriod())
                {
                    if (++gameRulesPolls is 10 or 60 || (gameRulesPolls > 60 && gameRulesPolls % 600 == 0))
                        Debug.WriteToDebug($"SetSkill waiting: gameRules={(Instance.GameRules == null ? "null" : "warmup")}, poll {gameRulesPolls}.", DebugCategory.Skill);

                    SafeTimer.Kill(setSkillTimer);
                    setSkillTimer = SafeTimer.Add(1f, SetSkill, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                    return;
                }

                gameRulesPolls = 0;
                setSkillRanThisRound = true;

                var validPlayers = ValidPlayers();

                RollSharedSkills();
                sharedSkillsRolled = false;
                if (Config.LoadedConfig.GameMode == (int)Config.GameModes.Debug && debugSkills.Count == 0)
                    debugSkills = [.. SkillData.Skills];

                var assignmentCounts = AssignmentCounts();
                PickContext? pickContext = null;
                int assigned = 0, noSkillPlayer = 0, notAlive = 0;

                foreach (var player in validPlayers)
                {
                    if (player == null) continue;
                    var teammates = validPlayers.Where(p => p != null && p.IsValid && p.Team == player.Team && p != player).ToList();
                    string teammateSkills = "";

                    var skillPlayer = PlayerManager.GetPlayer(player);
                    if (skillPlayer == null)
                    {
                        noSkillPlayer++;
                        continue;
                    }

                    skillPlayer.IsDrawing = false;
                    skillPlayer.HudOnDeathBlocked = null;
                    if (!player.IsAlive())
                    {
                        skillPlayer.Skill = Skills.None;
                        notAlive++;
                        continue;
                    }

                    jSkill_SkillInfo randomSkill = noneSkill;

                    Config.GameModes gameMode = (Config.GameModes)Config.LoadedConfig.GameMode;
                    if (gameMode == Config.GameModes.Normal || gameMode == Config.GameModes.FullRandom || gameMode == Config.GameModes.NoRepeat)
                    {
                        // Prefer the pick made at the end of the previous round; re-pick only when
                        // it no longer fits (team change, missing player, max reached).
                        if (nextRoundPicks.TryGetValue(player.Key(), out var pre) && IsPickStillValid(pre, player, validPlayers, assignmentCounts))
                            randomSkill = pre;
                        else
                        {
                            pickContext ??= BuildPickContext(validPlayers);
                            randomSkill = PickSkillForPlayer(player, skillPlayer, pickContext, assignmentCounts, gameMode);
                        }
                    }
                    else if (gameMode == Config.GameModes.TeamSkills)
                        randomSkill = player.Team == CsTeam.Terrorist ? tSkill : ctSkill;
                    else if (gameMode == Config.GameModes.SameSkills)
                        randomSkill = allSkill;
                    else if (gameMode == Config.GameModes.Debug)
                    {
                        if (debugSkills.Count == 0)
                            debugSkills = [.. SkillData.Skills];
                        randomSkill = debugSkills[0];
                        debugSkills.RemoveAt(0);
                        player.PrintToChat($"{SkillData.Skills.Count - debugSkills.Count}/{SkillData.Skills.Count}");
                    }

                    Instance?.SkillAction(skillPlayer.Skill.ToString(), "DisableSkill", [player]);
                    skillPlayer.Skill = randomSkill.Skill;
                    skillPlayer.SpecialSkill = Skills.None;

                    if (randomSkill.Skill != Skills.None)
                    {
                        if (assignmentCounts.TryGetValue(randomSkill.Skill, out var cnt)) assignmentCounts[randomSkill.Skill] = cnt + 1;
                        else assignmentCounts[randomSkill.Skill] = 1;
                    }

                    if (randomSkill.Skill == Skills.Illiterate)
                        Illiterate.Enable();

                    var playerIndex = player.Key();
                    SafeTimer.Add(.2f, () =>
                    {
                        var playerTarget = PlayerManager.GetController(playerIndex);
                        if (playerTarget == null || !playerTarget.IsValid) return;

                        if (SkillsInfo.GetValue<bool>(randomSkill.Skill, "disableOnFreezeTime") && SkillUtils.IsFreezeTime())
                            SafeTimer.Add(SecondsUntilLive(), () =>
                            {
                                var playerTarget = PlayerManager.GetController(playerIndex);
                                if (playerTarget == null || !playerTarget.IsValid) return;

                                if (PlayerManager.GetPlayer(playerTarget)?.Skill != randomSkill.Skill) return;
                                Debug.WriteToDebug("Enabling skill after freeze time: " + randomSkill.Skill, DebugCategory.Skill);
                                Instance?.SkillAction(randomSkill.Skill.ToString(), "EnableSkill", [playerTarget]);
                            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                        else
                        {
                            if (PlayerManager.GetPlayer(playerTarget)?.Skill != randomSkill.Skill) return;
                            Debug.WriteToDebug("Enabling skill: " + randomSkill.Skill, DebugCategory.Skill);
                            Instance?.SkillAction(randomSkill.Skill.ToString(), "EnableSkill", [playerTarget]);
                        }
                    }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

                    Debug.WriteToDebug($"Player {skillPlayer.PlayerName} has got the skill \"{SkillNames.Get(randomSkill.Skill)}\".", DebugCategory.Skill);
                    UpdateSkillHudExpired(skillPlayer, randomSkill.Skill);
                    assigned++;

                    if (randomSkill.Display)
                        SafeTimer.Add(.6f, () =>
                        {
                            var descTarget = PlayerManager.GetController(playerIndex);
                            if (descTarget == null || !descTarget.IsValid) return;

                            SkillUtils.PrintToChat(descTarget, $"{ChatColors.DarkRed}{descTarget.GetSkillName(randomSkill.Skill)}{ChatColors.Lime}: {descTarget.GetSkillDescription(randomSkill.Skill)}", border: "tb");
                        }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

                    if (Config.LoadedConfig.TeamMateSkillChatInfo)
                    {
                        SafeTimer.Add(.2f, () =>
                        {
                            if (player == null || !player.IsValid) return;

                            foreach (var teammate in teammates)
                            {
                                var teammateInfo = PlayerManager.GetPlayer(teammate);
                                if (teammateInfo != null && teammateInfo?.Skill != null)
                                {
                                    var skillInfo = SkillData.Skills.FirstOrDefault(p => p.Skill == teammateInfo.Skill);
                                    teammateSkills += $" {ChatColors.DarkRed}\u202A{teammate.PlayerName}\u202C{ChatColors.Lime}: {(skillInfo == null ? player.GetSkillName(Skills.None) : player.GetSkillName(skillInfo.Skill, teammateInfo.SkillChance))}\n";
                                }
                            }

                            if (!string.IsNullOrEmpty(teammateSkills))
                            {
                                SkillUtils.PrintToChat(player, string.Empty, title: player.GetTranslationWithoutIlliterate("teammate_skills"), border: "t");
                                foreach (string text in teammateSkills.Split("\n"))
                                    if (!string.IsNullOrEmpty(text))
                                        SkillUtils.PrintToChat(player, text, title: player.GetTranslationWithoutIlliterate("teammate_skills"), border: "");
                                if (!randomSkill.Display)
                                    SkillUtils.PrintToChat(player, string.Empty, title: player.GetTranslationWithoutIlliterate("teammate_skills"), border: "b");
                            }
                        }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                    }
                }

                nextRoundPicks.Clear();

                if (assigned == 0 && validPlayers.Count > 0)
                {
                    string counts = $"valid={validPlayers.Count}, noSkillPlayer={noSkillPlayer}, notAlive={notAlive}, connected={CountConnectedPlayers()}";
                    if (setSkillRetries < MaxSetSkillRetries)
                    {
                        setSkillRetries++;
                        Debug.WriteToDebug($"SetSkill assigned nothing ({counts}); retry {setSkillRetries}/{MaxSetSkillRetries} in .5s.", DebugCategory.Skill);
                        setSkillTimer = SafeTimer.Add(.5f, SetSkill, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                    }
                    else
                        Debug.WriteToDebug($"SetSkill assigned nothing ({counts}) and gave up after {MaxSetSkillRetries} retries.", DebugCategory.Skill);
                }
                else
                    setSkillRetries = 0;
            }
        }

        public static void SetRandomSkill(CCSPlayerController player)
        {
            lock (setLock)
            {
                var validPlayers = Utilities.GetPlayers().Where(p => p != null && p.IsValid && !p.IsHLTV && p.Team is CsTeam.CounterTerrorist or CsTeam.Terrorist).ToList();

                // TeamSkills: a late joiner must receive the skill their team already has this round.
                // Only roll a team skill if none was set yet (never re-roll it under teammates' feet).
                if (Config.LoadedConfig.GameMode == (int)Config.GameModes.TeamSkills)
                {
                    if (tSkill.Skill == Skills.None)
                    {
                        List<jSkill_SkillInfo> tSkills = [.. SkillData.Skills];
                        tSkills.RemoveAll(s => s.Skill == Skills.None || counterterroristSkills.Any(s2 => s2.Name == s.Skill.ToString()));
                        tSkill = tSkills.Count == 0 ? noneSkill : tSkills[Instance.Random.Next(tSkills.Count)];
                    }

                    if (ctSkill.Skill == Skills.None)
                    {
                        List<jSkill_SkillInfo> ctSkills = [.. SkillData.Skills];
                        ctSkills.RemoveAll(s => s.Skill == Skills.None || terroristSkills.Any(s2 => s2.Name == s.Skill.ToString()));
                        ctSkill = ctSkills.Count == 0 ? noneSkill : ctSkills[Instance.Random.Next(ctSkills.Count)];
                    }
                }

                if (player == null) return;
                var skillPlayer = PlayerManager.GetPlayer(player);
                if (skillPlayer == null) return;

                skillPlayer.IsDrawing = false;
                if (!player.IsAlive())
                {
                    skillPlayer.Skill = Skills.None;
                    return;
                }

                jSkill_SkillInfo randomSkill = noneSkill;
                if (Instance?.GameRules != null && Instance?.GameRules.WarmupPeriod == false)
                {
                    Config.GameModes gameMode = (Config.GameModes)Config.LoadedConfig.GameMode;
                    if (staticSkills.TryGetValue(player.Key(), out var staticSkill))
                        randomSkill = staticSkill;
                    else if (gameMode == Config.GameModes.Normal || gameMode == Config.GameModes.FullRandom || gameMode == Config.GameModes.NoRepeat)
                    {
                        // Same pick pipeline as the round-start assignment (permissions, team, pistol round, NoRepeat...).
                        var assignmentCounts = AssignmentCounts();
                        randomSkill = PickSkillForPlayer(player, skillPlayer, BuildPickContext(validPlayers), assignmentCounts, gameMode);
                    }
                    else if (gameMode == Config.GameModes.TeamSkills)
                        randomSkill = player.Team == CsTeam.Terrorist ? tSkill : ctSkill;
                    else if (gameMode == Config.GameModes.SameSkills)
                        randomSkill = allSkill;
                    else if (gameMode == Config.GameModes.Debug)
                    {
                        if (debugSkills.Count == 0)
                            debugSkills = [.. SkillData.Skills];
                        randomSkill = debugSkills[0];
                        debugSkills.RemoveAt(0);
                        player.PrintToChat($"{SkillData.Skills.Count - debugSkills.Count}/{SkillData.Skills.Count}");
                    }
                }

                Instance?.SkillAction(skillPlayer.Skill.ToString(), "DisableSkill", [player]);
                skillPlayer.Skill = randomSkill.Skill;
                skillPlayer.SpecialSkill = Skills.None;

                if (randomSkill.Display && Config.LoadedConfig.YourSkillChatInfo)
                    SkillUtils.PrintToChat(player, $"{ChatColors.DarkRed}{player.GetSkillName(randomSkill.Skill)}{ChatColors.Lime}: {player.GetSkillDescription(randomSkill.Skill)}", border: "tb");

                if (randomSkill.Skill == Skills.Illiterate)
                    Illiterate.Enable();

                SafeTimer.Add(.2f, () =>
                {
                    if (PlayerManager.GetPlayer(player)?.Skill != randomSkill.Skill) return;
                    if (SkillsInfo.GetValue<bool>(randomSkill.Skill, "disableOnFreezeTime") && SkillUtils.IsFreezeTime())
                        SafeTimer.Add(SecondsUntilLive(), () =>
                        {
                            if (PlayerManager.GetPlayer(player)?.Skill != randomSkill.Skill) return;
                            Instance?.SkillAction(randomSkill.Skill.ToString(), "EnableSkill", [player]);
                        }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                    else
                        Instance?.SkillAction(randomSkill.Skill.ToString(), "EnableSkill", [player]);
                }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

                Debug.WriteToDebug($"Player {skillPlayer.PlayerName} has got the skill \"{SkillNames.Get(randomSkill.Skill)}\".", DebugCategory.Skill);
                UpdateSkillHudExpired(skillPlayer, randomSkill.Skill);
            }
        }

        public static DateTime GetFreezeTimeEnd() => freezeTimeEnd;
    }
}
