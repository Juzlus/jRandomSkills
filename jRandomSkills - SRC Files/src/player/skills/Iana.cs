using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using jRandomSkills.src.utils;
using src.utils;
using System.Collections.Concurrent;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;
using Vector = CounterStrikeSharp.API.Modules.Utils.Vector;

namespace src.player.skills
{
    public class Iana : ISkill
    {
        private const Skills skillName = Skills.Iana;
        private static readonly ConcurrentDictionary<uint, PlayerSkill> playersInfo = [];
        private static readonly ConcurrentDictionary<uint, byte> consumedClones = [];
        private static readonly object setLock = new();

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
            Localization.RegisterDescriptionArgs(skillName, () => [SkillsInfo.GetValue<float>(skillName, "Duration")]);
        }

        public static void NewRound()
        {
            foreach (var playerSkill in playersInfo.Values)
                KillClone(playerSkill);

            lock (setLock)
            {
                playersInfo.Clear();
                consumedClones.Clear();
            }
        }

        public static void BombBegindefuse(EventBombBegindefuse @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null) return;

            if (!playersInfo.TryGetValue(player.Key(), out var playerSkill) || playerSkill.CloneProp == null)
                return;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid) return;

            SafeTimer.AddTick(10, () =>
            {
                if (pawn == null || !pawn.IsValid) return;

                pawn.IsDefusing = false;
                pawn.BlockingUseActionInProgress = CSPlayerBlockingUseAction_t.k_CSPlayerBlockingUseAction_None;

                SkillUtils.NetworkChanged(pawn, "CCSPlayerPawn", "m_bIsDefusing");
                SkillUtils.NetworkChanged(pawn, "CCSPlayerPawn", "m_iBlockingUseActionInProgress");

                foreach (var bomb in Utilities.FindAllEntitiesByDesignerName<CPlantedC4>("planted_c4"))
                {
                    if (!bomb.IsValid)
                        continue;

                    bomb.BeingDefused = false;
                    bomb.DefuseCountDown = 0f;

                    SkillUtils.NetworkChanged(bomb, "CPlantedC4", "m_bBeingDefused");
                    SkillUtils.NetworkChanged(bomb, "CPlantedC4", "m_flDefuseCountDown");
                }
            });
        }

        public static void BombBeginplant(EventBombBeginplant @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null) return;
            
            if (!playersInfo.TryGetValue(player.Key(), out var playerSkill) || playerSkill.CloneProp == null)
                return;
            
            CancelUse(player);
        }

        private static void CancelUse(CCSPlayerController player)
        {
            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid) return;

            var movement = pawn.MovementServices;
            if (movement == null) return;

            var buttons = movement.Buttons.ButtonStates;
            buttons[0] &= ~(ulong)PlayerButtons.Use;
        }

        public static void WeaponPickup(EventItemPickup @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null) return;

            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
                if (playerSkill.CloneProp != null)
                    BlockWeapon(player, true);
        }

        public static void WeaponEquip(EventItemEquip @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null) return;

            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
                if (playerSkill.CloneProp != null)
                    BlockWeapon(player, true);
        }

        public static void UseSkill(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn?.CBodyComponent == null) return;

            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
                if (playerSkill.CloneProp == null && playerSkill.NextUse <= SkillUtils.Tick)
                {
                    UpdateWeapons(player, playerSkill);
                    CreateClone(playerSkill);
                }
                else if (playerSkill.CloneProp != null)
                    KillClone(playerSkill);
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;
            playersInfo.TryAdd(player.Key(), new PlayerSkill
            {
                PlayerIndex = player.Key(),
                CloneProp = null,
                NextUse = 0,
                UseTime = 0,
            });
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null) return;
            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
                KillClone(playerSkill);
            playersInfo.TryRemove(player.Key(), out _);
            EntityManager.DestroyPlayerEntities(player.Key());
            SkillUtils.ResetPrintHTML(player);
        }

        private static void UpdateWeapons(CCSPlayerController player, PlayerSkill playerSkill)
        {
            if (player == null || !player.IsValid) return;

            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn == null || !playerPawn.IsValid || playerPawn.WeaponServices == null) return;

            playerSkill.Weapons.Clear();

            foreach (var weapon in playerPawn.WeaponServices.MyWeapons)
                if (weapon != null && weapon.IsValid && weapon.Value != null && weapon.Value.IsValid)
                    playerSkill.Weapons.Add(weapon.Value.AttributeManager.Item.ItemID);
        }

        private static void KillClone(PlayerSkill playerSkill)
        {
            HideSkillHud(playerSkill.PlayerIndex);

            var player = PlayerManager.GetController(playerSkill.PlayerIndex);
            if (player == null || !player.IsValid) return;

            SkillSounds.Emit(player, "SolidMetal.BulletImpact", SkillsInfo.GetValue<float>(skillName, "soundVolume"));

            CDynamicProp? cloneProp = null;
            if (playerSkill.CloneProp != null)
                cloneProp = Utilities.GetEntityFromIndex<CDynamicProp>((int)playerSkill.CloneProp);

            if (cloneProp != null && cloneProp.IsValid && cloneProp.AbsOrigin != null && cloneProp.AbsRotation != null)
            {
                var playerPawn = player.PlayerPawn.Value;
                if (playerPawn != null && playerPawn.IsValid)
                {
                    float currentTime = Server.CurrentTime;
                    Vector pos = new(cloneProp.AbsOrigin.X, cloneProp.AbsOrigin.Y, cloneProp.AbsOrigin.Z);

                    Server.NextFrame(() =>
                    {
                        if (playerPawn == null || !playerPawn.IsValid) return;
                        if (currentTime - GetRoundStartTime() > 1)
                            playerPawn.Teleport(pos);
                    });
                }
                EntityManager.DestroyEntity(cloneProp.Index);
                EntityManager.DestroyEntityByType($"Clone_{cloneProp.Entity?.Name}");
                playerSkill.CloneProp = null;
            }

            var eventTarget = PlayerManager.GetPlayerFromEvent(player);
            if (eventTarget != null && eventTarget.IsValid)
                SkillUtils.ApplyScreenColor(eventTarget, 0, 0, 0, 0, 10, 0, 2);

            BlockWeapon(player, false);
            playerSkill.NextUse = SkillUtils.Tick + SkillsInfo.GetValue<float>(skillName, "Cooldown") * 64;
            playerSkill.UseTime = 0;
            playerSkill.Recharging = true;
        }

        public static void OnTick()
        {
            if (!SkillUtils.IsHudFrame()) return;
            foreach (var playerSkill in playersInfo.Values)
                UpdateHUD(playerSkill);
        }

        private static CDynamicProp? CreateClone(PlayerSkill playerSkill)
        {
            var player = PlayerManager.GetController(playerSkill.PlayerIndex);
            if (player == null || !player.IsValid) return null;

            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn == null || !playerPawn.IsValid || playerPawn.AbsOrigin == null || playerPawn.AbsRotation == null) return null;

            if (!((PlayerFlags)playerPawn.Flags).HasFlag(PlayerFlags.FL_ONGROUND))
            {
                playerSkill.InfoTime = SkillUtils.Tick;
                return null;
            }

            QAngle angle = new(0, playerPawn.EyeAngles.Y, 0);
            Vector pos = playerPawn.AbsOrigin + SkillUtils.GetForwardVector(angle) * 50;
            pos.Z += 2;

            if (!CheckPosition(player, pos))
            {
                pos.Z += 10;
                if (!CheckPosition(player, pos))
                {
                    playerSkill.InfoTime = SkillUtils.Tick;
                    return null;
                }
            }

            string idleAnim = "idle_for_turns_stand_knife";
            var (clone, cloneClone) = EntityManager.CreatePlayerReplica($"IanaClone_{SkillUtils.Tick}_{player.Key()}", player, 1f, idleAnim, idleAnim);
            if (clone == null || !clone.IsValid || cloneClone == null || !cloneClone.IsValid) return null;

            Server.NextFrame(() =>
            {
                if (player == null || !player.IsValid) return;
                if (playerPawn == null || !playerPawn.IsValid || playerPawn.AbsOrigin == null || playerPawn.AbsRotation == null) return;

                if (clone == null || !clone.IsValid) return;

                clone.SetModel(playerPawn!.CBodyComponent!.SceneNode!.GetSkeletonInstance().ModelState.ModelName);
                clone.Teleport(playerPawn.AbsOrigin, new QAngle(0, playerPawn.V_angle.Y, 0));

                playerPawn.Teleport(pos);

                var eventTarget = PlayerManager.GetPlayerFromEvent(player);
                if (eventTarget != null && eventTarget.IsValid)
                    SkillUtils.ApplyScreenColor(eventTarget, r: 255, g: 255, b: 0, a: 20, duration: 100, holdTime: 1020);

                BlockWeapon(player, true);

                playerSkill.UseTime = SkillUtils.Tick;
                playerSkill.NextUse = SkillUtils.Tick + 64000;
                playerSkill.CloneProp = clone.Index;

                ShowSkillHud(player);
                UpdateSkillHud(player, (int)Math.Ceiling(SkillsInfo.GetValue<float>(skillName, "Duration")));

                consumedClones.TryRemove(clone.Index, out _);

                SafeTimer.Add(SkillsInfo.GetValue<float>(skillName, "Duration"), () =>
                {
                    if (playerSkill.CloneProp != null)
                        KillClone(playerSkill);
                }, TimerFlags.STOP_ON_MAPCHANGE);

                uint playerIndex = player.Key();

                Timer? cloneTimer = null;
                cloneTimer = SafeTimer.Add(2f, () =>
                {
                    var target = PlayerManager.GetController(playerIndex);
                    if (target == null || !target.IsValid || !target.IsAlive())
                    {
                        SafeTimer.Kill(cloneTimer);
                        return;
                    }

                    if (!playersInfo.TryGetValue(target.Key(), out var playerSkill) || playerSkill.CloneProp == null)
                    {
                        SafeTimer.Kill(cloneTimer);
                        return;
                    }

                    var eventTarget = PlayerManager.GetPlayerFromEvent(player);
                    if (eventTarget == null || !eventTarget.IsValid)
                    {
                        SafeTimer.Kill(cloneTimer);
                        return;
                    }

                    SkillUtils.ApplyScreenColor(eventTarget, r: 255, g: 255, b: 0, a: 20, duration: 100, holdTime: 1020);
                }, TimerFlags.STOP_ON_MAPCHANGE | TimerFlags.REPEAT);
            });

            return clone;
        }

        private static bool CheckPosition(CCSPlayerController player, Vector endPos)
        {
            var playerPawn = player.PlayerPawn.Value;

            Vector start = new(playerPawn!.AbsOrigin!.X, playerPawn!.AbsOrigin!.Y, endPos.Z);
            var result = RayTrace.TraceHullShape(start, endPos, player);

            if (!result.HasValue)
                return false;

            return !result.Value.DidHit;
        }

        private static float CalculateDamage(CCSPlayerController player, string weaponName, float damage, bool isHeadshot)
        {
            float calculatedDamage = damage;

            var weapon = Utilities.FindAllEntitiesByDesignerName<CCSWeaponBase>(weaponName).FirstOrDefault();
            if (weapon == null) return calculatedDamage;

            var vdata = weapon.GetVData<CCSWeaponBaseVData>();
            if (vdata == null) return calculatedDamage;

            float penetration = vdata.ArmorRatio * .5f;

            var eventPlayer = PlayerManager.GetPlayerFromEvent(player);
            if (eventPlayer == null || !eventPlayer.IsValid)
                return calculatedDamage;

            if (isHeadshot)
            {
                calculatedDamage *= vdata.HeadshotMultiplier;
                if (eventPlayer.PawnHasHelmet)
                    calculatedDamage *= penetration;
            }
            else
                if (eventPlayer.PawnArmor > 0)
                    calculatedDamage *= penetration;

            return calculatedDamage;
        }

        private static CCSPlayerController? GetShooter(CTakeDamageInfo info)
        {
            var attackerEnt = info.Attacker?.Value;
            if (attackerEnt == null || !attackerEnt.IsValid) return null;

            var attackerPawn = new CCSPlayerPawn(attackerEnt.Handle);
            if (!attackerPawn.IsValid || attackerPawn.DesignerName != "player") return null;
            if (attackerPawn.Controller?.Value == null) return null;

            var shooter = PlayerManager.GetPlayerEvent(attackerPawn.Controller.Value.As<CCSPlayerController>());
            return shooter != null && shooter.IsValid ? shooter : null;
        }

        private static void AbsorbWithClone(CBaseEntity damagedEntity, CTakeDamageInfo damageInfo)
        {
            if (damageInfo.Damage <= 0) return;

            CCSPlayerPawn victimPawn = new(damagedEntity.Handle);
            if (!victimPawn.IsValid || victimPawn.DesignerName != "player") return;

            var victimController = victimPawn.Controller?.Value;
            if (victimController == null || !victimController.IsValid) return;

            var victim = PlayerManager.GetPlayerEvent(victimController.As<CCSPlayerController>());
            if (victim == null || !victim.IsValid) return;

            if (PlayerManager.GetPlayer(victim)?.Skill != skillName) return;
            if (!playersInfo.TryGetValue(victim.Key(), out var playerSkill)) return;
            if (SkillUtils.IsFriendlyFireBlocked(damageInfo, victimPawn)) return;

            bool hasClone = playerSkill.CloneProp != null;
            if (!hasClone && playerSkill.LastHit + 4 <= SkillUtils.Tick) return;

            damageInfo.Damage = 0;

            if (!hasClone) return;

            KillClone(playerSkill);
            playerSkill.LastHit = SkillUtils.Tick;
        }

        public static void OnTakeDamage(CBaseEntity damagedEntity, CTakeDamageInfo damageInfo)
        {
            if (SkillsInfo.GetValue<bool>(skillName, "disableOnFreezeTime") && SkillUtils.IsFreezeTime()) return;

            if (damagedEntity == null || damagedEntity.Entity == null || damageInfo == null)
                return;

            if (string.IsNullOrEmpty(damagedEntity.Entity.Name) || !damagedEntity.Entity.Name.StartsWith("IanaClone_"))
            {
                AbsorbWithClone(damagedEntity, damageInfo);
                return;
            }

            var nameParams = damagedEntity.Entity.Name.Split('_')[2];
            _ = uint.TryParse(nameParams, out uint userIndex);
            if (userIndex == 0) return;

            var player = PlayerManager.GetController(userIndex);
            if (player == null || !player.IsValid) return;

            if (SkillUtils.IsFriendlyFireBlocked(damageInfo, player.PlayerPawn.Value))
            {
                damageInfo.Damage = 0;
                return;
            }

            float dealDamage = damageInfo.Damage;

            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
            {
                CDynamicProp? cloneProp = null;
                if (playerSkill.CloneProp != null)
                    cloneProp = Utilities.GetEntityFromIndex<CDynamicProp>((int)playerSkill.CloneProp);

                if (cloneProp != null && cloneProp.IsValid && cloneProp.AbsOrigin != null)
                {
                    Vector pos = damageInfo.DamagePosition;
                    Vector posCl = cloneProp.AbsOrigin;

                    bool isHead = false;
                    float viewOffset = 63.27f;
                    float diff = 2f;

                    if (pos.Z >= posCl.Z + viewOffset - diff)
                        isHead = true;

                    float damage = damageInfo.Damage;
                    string? weapon = damageInfo.Ability?.Value?.DesignerName;
                    if (weapon != null)
                        dealDamage = CalculateDamage(player, weapon, damage, isHead);
                }

                if (playerSkill.CloneProp != null && !consumedClones.TryAdd(playerSkill.CloneProp.Value, 0))
                    return;

                KillClone(playerSkill);

                var playerPawn = player.PlayerPawn.Value;
                if (playerPawn != null)
                {
                    KillfeedIcons? killfeed = KillfeedIconsExtensions.FromWeaponName(damageInfo.Ability?.Value?.DesignerName);
                    SkillUtils.TakeHealth(playerPawn, (int)dealDamage, GetShooter(damageInfo), killfeed ?? KillfeedIcons.Leg);
                }
            }
        }

        private static float GetRoundStartTime()
        {
            try
            {
                var gameRules = jRandomSkills.Instance?.GameRules;
                if (gameRules == null || gameRules.Handle == IntPtr.Zero) return float.MinValue;
                return gameRules.RoundStartTime;
            }
            catch { return float.MinValue; }
        }

        private static void BlockWeapon(CCSPlayerController player, bool block)
        {
            if (player == null || !player.IsValid) return;
            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.WeaponServices == null) return;

            foreach (var weapon in pawn.WeaponServices.MyWeapons)
                if (weapon != null && weapon.IsValid && weapon.Value != null && weapon.Value.IsValid)
                {
                    weapon.Value.NextPrimaryAttackTick = block ? int.MaxValue : SkillUtils.Tick;
                    weapon.Value.NextSecondaryAttackTick = block ? int.MaxValue : SkillUtils.Tick;

                    NetStateFast.Changed(weapon.Value, "CBasePlayerWeapon", "m_nNextPrimaryAttackTick");
                    NetStateFast.Changed(weapon.Value, "CBasePlayerWeapon", "m_nNextSecondaryAttackTick");
                }
        }

        private static void UpdateHUD(PlayerSkill playerSkill)
        {
            if (playerSkill == null) return;

            var player = PlayerManager.GetController(playerSkill.PlayerIndex);
            if (player == null || !player.IsValid) return;

            float cooldown = 0;
            float time1 = (playerSkill.NextUse - SkillUtils.Tick) / 64;
            cooldown = (int)Math.Ceiling(Math.Max(time1, 0));

            if (cooldown == 0 && playerSkill.Recharging)
            {
                playerSkill.Recharging = false;
                SkillSounds.Ready(player, skillName);
            }

            float duration = 0;
            float time2 = SkillsInfo.GetValue<float>(skillName, "Duration") - (SkillUtils.Tick - playerSkill.UseTime) / 64;
            duration = (int)Math.Ceiling(Math.Max(time2, 0));

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;

            if (playerSkill.CloneProp != null)
                UpdateSkillHud(player, (int)duration);

            if (playerSkill.InfoTime + (64 * 2) > SkillUtils.Tick)
                playerInfo.PrintHTML = $"{player.GetTranslation("shade_nospace")}";
            else if (cooldown == 0 && duration == 0)
                playerInfo.PrintHTML = null;
            else if (duration > 0)
                playerInfo.PrintHTML = $"{player.GetTranslation("hud_info", $"<font color='#00FF00'>{duration}</font>")}";
            else if (cooldown > 0)
                playerInfo.PrintHTML = $"{player.GetTranslation("hud_info", $"<font color='#FF0000'>{cooldown}</font>")}";
        }

        public static bool OnWeaponCanAcquire(DynamicHook hook, CCSPlayerController player, CEconItemView econItem, CCSWeaponBaseVData vdata)
        {
            string weaponName = vdata.Name;
            if (string.IsNullOrEmpty(weaponName)) return false;

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo?.Skill != skillName) return false;

            if (!playersInfo.TryGetValue(player.Key(), out var playerSkill)) return false;
            if (playerSkill.CloneProp == null || playerSkill.Weapons.Contains(econItem.ItemID)) return false;

            hook.SetReturn(AcquireResult.InvalidItem);
            return true;
        }

        public static bool WeaponDrop(DynamicHook hook, CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return false;

            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
                if (playerSkill.CloneProp != null)
                {
                    hook.SetReturn(1);
                    return true;
                }

            return false;
        }

        private static void ShowSkillHud(CCSPlayerController player)
        {
            PanoramaHud.ShowSkillHud(player, new SkillHud(PanoramaHud.IanaSkill,
                SkillsInfo.GetValue<bool>(skillName, "hudDisableOnScoreboard"),
                SkillsInfo.GetValue<bool>(skillName, "hudDisableInBuyMenu"),
                SkillsInfo.GetValue<bool>(skillName, "hudDisableOthers")));

            SkillUtils.SetPlayerHideHUD(player, skillName, SkillUtils.HideHudFlags.All, false);
            SkillUtils.SetMoneyHud(player, skillName, false);
        }

        private static void UpdateSkillHud(CCSPlayerController player, float remaining)
        {
            (string Name, string Value)[] texts =
            [
                ("hologram_hud_active", player.GetTranslationWithoutIlliterate("iana_hud_active")),
                ("hologram_hud_timer", player.GetTranslationWithoutIlliterate("iana_hud_timer", [remaining]))
            ];

            PanoramaHud.UpdateSkillVars(player, PanoramaHud.IanaSkill, texts);
        }

        private static void HideSkillHud(uint playerKey)
        {
            var player = PlayerManager.GetController(playerKey);
            if (player == null || !player.IsValid) return;

            PanoramaHud.HideSkillHud(player, PanoramaHud.IanaSkill);
            SkillUtils.SetPlayerHideHUD(player, skillName, SkillUtils.HideHudFlags.All, true);
            SkillUtils.SetMoneyHud(player, skillName, true);
        }

        public class PlayerSkill
        {
            public required uint PlayerIndex { get; set; }
            public uint? CloneProp { get; set; }
            public float NextUse { get; set; }
            public bool Recharging { get; set; }
            public float UseTime { get; set; }
            public int InfoTime { get; set; }
            public int LastHit { get; set; }
            public List<ulong> Weapons { get; set; } = [];
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = true, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Rare, float cooldown = 30, float duration = 10, float soundVolume = .6f, bool hudDisableOnScoreboard = false, bool hudDisableInBuyMenu = false, bool hudDisableOthers = true) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public float Cooldown { get; set; } = cooldown;
            public float Duration { get; set; } = duration;
            public bool HudDisableOnScoreboard { get; set; } = hudDisableOnScoreboard;
            public bool HudDisableInBuyMenu { get; set; } = hudDisableInBuyMenu;
            public bool HudDisableOthers { get; set; } = hudDisableOthers;
        }
    }
}
