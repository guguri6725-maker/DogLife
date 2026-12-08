using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.IO.Compression;
using Fusion;
using UnityEngine;

namespace DogLife
{
    // 입력은 소유자에게만 열고, 피해·소지품 변경은 방장이 확정합니다.
    [DefaultExecutionOrder(-200)]
    public sealed partial class ValleyNetworkActor : NetworkBehaviour
    {
        public PlayerMotor motor;
        public ValleyInventory bag;
        public PlayerCamera view;
        public ValleyHUD hud;
        public GameObject spectatorPanel;
        public UnityEngine.UI.Text spectatorLabel;
        public static readonly List<ValleyNetworkActor> Players = new List<ValleyNetworkActor>();
        public static ValleyNetworkActor Local { get; private set; }
        public bool IsLocal => Object && Object.IsValid && Object.HasInputAuthority;
        public bool Ready => Object && Object.IsValid && LoadoutReady;
        public bool Applying { get; private set; }
        public CombatHealth Health => bag.health;
        public PlayerInventory Inventory => bag.inventory;
        public enum Command { Press, Release, Cancel, Weapon, Potion, Drink, Deselect, Move, EquipWeapon, UnequipWeapon, EquipPotion, UnequipPotion, Merge, Drop, Pickup, BossTravel }
        [Networked] public Vector3 Position { get; set; }
        [Networked] public Vector3 Facing { get; set; }
        [Networked] public Vector3 Aim { get; set; }
        [Networked] public Vector3 AimForward { get; set; }
        [Networked] public Vector3 Velocity { get; set; }
        [Networked] public Vector2 Move { get; set; }
        [Networked] public float HitPoints { get; set; }
        [Networked] public float Mana { get; set; }
        [Networked] public float Recovery { get; set; }
        [Networked] public float DashCooldown { get; set; }
        [Networked] public int PoseFlags { get; set; }
        [Networked] public int BagRevision { get; set; }
        [Networked] public int BagLength { get; set; }
        [Networked, Capacity(4096)] public NetworkArray<byte> BagBytes => default;
        // Zero is the unconfigured state. Packed RGB is offset by one so black is a valid choice.
        [Networked] public int CharacterColor { get; set; }
        [Networked] public int CharacterKind { get; set; }
        [Networked] public ValleyActiveSkills ActiveSkills { get; set; }
        PlayerSpiritVisual characterVisual;
        int appliedColor = -1, appliedKind = -1;

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority, HostMode = RpcHostMode.SourceIsHostPlayer)]
        void RPC_SetCharacter(int kind, int rgb, ValleyActiveSkills skills) => SetCharacter(kind, rgb, skills);

        void SetCharacter(int kind, int rgb, ValleyActiveSkills skills)
        {
            if (CharacterColor != 0) return;
            CharacterKind = Mathf.Clamp(kind, 0, ValleyCharacterCatalog.Shared.characters.Length - 1);
            ActiveSkills = skills.ForCharacter(ValleyCharacterCatalog.Shared.characters[CharacterKind].id);
            CharacterColor = (rgb & 0xffffff) + 1;
        }

        void RefreshCharacter()
        {
            if (!characterVisual || (appliedColor == CharacterColor && appliedKind == CharacterKind)) return;
            int rgb = CharacterColor == 0 ? 0xAB6630 : CharacterColor - 1;
            characterVisual.ApplyCharacter(CharacterKind, new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
            appliedColor = CharacterColor;
            appliedKind = CharacterKind;
        }

        BasicWeaponCombat combat;
        ValleyPotionUse potion;
        Rigidbody body;
        int appliedRevision = -1, spectatorIndex;
        string lastBag;
        float nextSend, nextBag, lastMoveAt, nextDashAllowed, lastCommandAt;
        int commandsThisSecond;
        bool died;
        Vector3 receivedPosition;
        public void ReportImpact(Vector3 point,Vector3 direction,float power,Color tint,int attacker, float damage, bool emphasized, int group, bool cameraFeedback,bool contactVfx=true,bool enhancedSword=false,bool axeImpact=false)
        { if(Object&&Object.IsValid&&HasStateAuthority)RPC_Impact(point,direction,power,tint,attacker,damage,emphasized,group,cameraFeedback,contactVfx,enhancedSword,axeImpact); }
        [Rpc(RpcSources.StateAuthority,RpcTargets.All)]
        void RPC_Impact(Vector3 point,Vector3 direction,float power,Color tint,int attacker, float damage, bool emphasized, int group, bool cameraFeedback,bool contactVfx,bool enhancedSword,bool axeImpact)
        { ValleyNetworkImpact.Replay(point,direction,power,tint,attacker,Health,damage,emphasized,group,cameraFeedback,contactVfx,enhancedSword,axeImpact); }
        public override void Spawned()
        {
            Players.Add(this);
            combat = motor.GetComponent<BasicWeaponCombat>(); potion = motor.GetComponent<ValleyPotionUse>();
            body = motor.GetComponent<Rigidbody>();
            characterVisual = motor.GetComponent<PlayerSpiritVisual>();
            corpse = motor.GetComponent<SoloPlayerCorpse>();
            pickup = bag.GetComponent<ValleyItemPickup>();
            if (IsLocal)
            {
                var profile = ValleyCharacterProfile.Load();
                int rgb = profile == null ? 0xAB6630 : Convert.ToInt32(profile.hex.TrimStart('#'), 16);
                int kind = ValleyCharacterCatalog.Shared.IndexOf(profile?.characterId);
                var skills = ValleyActiveSkills.Load(profile);
                if (HasStateAuthority) SetCharacter(kind, rgb, skills);
                else RPC_SetCharacter(kind, rgb, skills);
            }
            // 출전 소지품이 방장에게 승인되기 전에는 조작을 열지 않습니다.
            motor.readInput = false; bag.weapons.readInput = false;
            body.isKinematic = !IsLocal;
            if (!IsLocal) { motor.movementCamera = null; bag.weapons.aimCamera = null; }
            foreach (var camera in GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var listener in GetComponentsInChildren<AudioListener>(true)) listener.enabled = IsLocal;
            foreach (var canvas in GetComponentsInChildren<Canvas>(true)) canvas.enabled = IsLocal;
            foreach (var raycaster in GetComponentsInChildren<UnityEngine.UI.GraphicRaycaster>(true)) raycaster.enabled = IsLocal;
            if (bag.previewModel) bag.previewModel.gameObject.SetActive(IsLocal);
            view.enabled = IsLocal; view.GetComponent<Camera>().enabled = IsLocal;
            hud.enabled = IsLocal;
            pickup.enabled = IsLocal;
            if (spectatorPanel) spectatorPanel.SetActive(false);
            if (IsLocal)
            {
                Local = this; bag.BecomeLocalInventory(); bag.economy.BecomeLocalEconomy();
                pickup.corpseWindow.BindLocalNetworkView(ValleyNetworkScene.Instance.corpseWindowTemplate);
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            var scene = ValleyNetworkScene.Instance;
            if (scene) { hud.encounter = scene.boss; hud.bossHealth = scene.boss.GetComponent<CombatHealth>(); }
            if (HasStateAuthority)
            {
                int index = Math.Max(0, Object.InputAuthority.PlayerId - 1);
                motor.transform.position = scene.SpawnPosition + scene.SpawnRight * ((index % 4) * 2.5f);
                body.position=motor.transform.position; motor.SetRespawnPoint(motor.transform.position);
                Position = motor.transform.position; Facing = motor.Facing; HitPoints = Health.Current;
                PublishBag();
            }
            else { motor.transform.position = Position; body.position = Position; }
            receivedPosition = Position; lastMoveAt = Time.unscaledTime;
            if (IsLocal && ValleyFusionRoomService.Instance) ValleyFusionRoomService.Instance.BeginLocalLoadout(this);
        }
        public override void Despawned(NetworkRunner runner, bool hasState)
        { CleanupAxeHook(); CleanupBamboo(); Players.Remove(this); if (Local == this) Local = null; }
        void OnDestroy() { Players.Remove(this); if (Local == this) Local = null; }
        public bool Request(Command command, string id = "", string second = "", int x = 0, int y = 0)
        {
            if (Applying) return false;
            if (!Ready || ReturningToLobby) return true;
            if (IsLocal && !Health.Dead) RPC_Command(command, id ?? "", second ?? "", x, y);
            return true;
        }
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_Command(Command command, string id, string second, int x, int y)
        {
            if (!LoadoutReady || ReturningToLobby || Health.Dead || id.Length > 64 || second.Length > 64) return;
            // 포획 중에는 무기 교체·일반 공격·소지품 변경이 시전 결과를 덮어쓰지 않습니다.
            if (AxeHookBlocksAction) return;
            if (Time.unscaledTime - lastCommandAt >= 1) { lastCommandAt = Time.unscaledTime; commandsThisSecond = 0; }
            if (++commandsThisSecond > 60) return;
            Applying = true;
            try
            {
                switch (command)
                {
                    case Command.Press: if (!BambooBlocksAction && WhirlwindStartTick == 0 && combat.CanPressAttack && !potion.IsHolding) { combat.PressAttack(); RPC_Presentation(command, x); } break;
                    // 완충 여부는 방장이 결정해 한 프레임에 도착한 입력도 같은 공격으로 재생합니다.
                    case Command.Release: combat.ReleaseAttack(); RPC_Presentation(command, combat.HeavyReleaseKind); break;
                    case Command.Cancel: combat.Cancel(); RPC_Presentation(command, x); break;
                    case Command.Weapon: if (Inventory.SelectSlot(x)) { potion.Deselect(); RPC_Presentation(Command.Deselect, 0); } break;
                    case Command.Potion: if (potion.SelectSlot(x)) RPC_Presentation(command, x); break;
                    case Command.Drink: if (!BambooBlocksAction && potion.TryDrink()) RPC_Presentation(command, x); break;
                    case Command.Deselect: potion.Deselect(); RPC_Presentation(command, x); break;
                    case Command.BossTravel:
                        var shortcut=FindFirstObjectByType<GuardianBossShortcut>();
                        if(shortcut && shortcut.NetworkArrival && Physics.Raycast(shortcut.NetworkArrival.position+Vector3.up*20,Vector3.down,out var floor,40,motor.groundMask,QueryTriggerInteraction.Ignore))
                            Teleport(floor.point+Vector3.up*.15f);
                        break;
                    case Command.Pickup:
                        var item = ValleyNetworkDrop.Find(x);
                        if (item && item.CanRecover(this)) bag.TryReceiveWorldItem(item.item);
                        break;
                    default: bag.ApplyNetworkCommand(command, id, second, x, y); break;
                }
                PublishBag();
            }
            finally { Applying = false; }
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_Presentation(Command command, int slot)
        {
            if (HasStateAuthority) return;
            Applying = true;
            try
            {
                if (command == Command.Press) combat.PressAttack();
                else if (command == Command.Release) combat.ReleaseAttack(slot);
                else if (command == Command.Cancel) combat.Cancel();
                else if (command == Command.Potion) potion.SelectSlot(slot);
                else if (command == Command.Drink) potion.TryDrink();
                else if (command == Command.Deselect) potion.Deselect();
            }
            finally { Applying = false; }
        }
        // 이동은 소유자에서 즉시 반응하고 방장은 시간당 이동 거리와 대시 쿨타임을 검사합니다.
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority, Channel = RpcChannel.Unreliable, TickAligned = false)]
        void RPC_Movement(Vector3 position, Vector3 facing, Vector3 aim, Vector3 aimForward, Vector3 velocity, Vector2 move, int flags)
        {
            if (!LoadoutReady || ReturningToLobby || Health.Dead || !Finite(position) || !Finite(aim) || !Finite(aimForward) || !Finite(facing) || !Finite(velocity)) return;
            float now = Time.unscaledTime, elapsed = Mathf.Clamp(now - lastMoveAt, .01f, .35f);
            // 승인된 끌어오기·밀치기는 제자리 시전보다 우선하므로 보정으로 되돌리지 않습니다.
            if (!BambooPushed && ((BarkStartTick != 0 && BarkSkill && BarkSkill.CanContinue) || AxeHookBlocksAction))
            {
                // 시전 승인 직전 전송된 이동 패킷도 발을 고정한 자세를 밀어내지 못합니다.
                var fixedPosition = new Vector3(Position.x, position.y, Position.z);
                if (Vector3.ProjectOnPlane(position - fixedPosition, Vector3.up).sqrMagnitude > .04f)
                    RPC_Correct(fixedPosition);
                position = fixedPosition; move = Vector2.zero;
                velocity.x = velocity.z = 0; flags &= 1;
            }
            bool dash = (flags & 2) != 0;
            if (dash && (PoseFlags & 2) == 0)
            {
                if (now + .12f < nextDashAllowed) { RPC_Correct(Position); return; }
                nextDashAllowed = now + motor.dashCooldown;
            }
            float maximum = Mathf.Max(motor.moveSpeed, motor.dashSpeed) * elapsed + 1.2f;
            if ((position - receivedPosition).sqrMagnitude > maximum * maximum) { RPC_Correct(Position); return; }
            Position = receivedPosition = position; Facing = facing.normalized; Aim = aim;
            AimForward = aimForward.normalized;
            Velocity = Vector3.ClampMagnitude(velocity, motor.dashSpeed + 15); Move = Vector2.ClampMagnitude(move, 1);
            PoseFlags = flags & 7; DashCooldown = Mathf.Max(0, nextDashAllowed - now); lastMoveAt = now;
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_Correct(Vector3 position)
        {
            if (Health.Dead) return;
            var spirit=motor.GetComponent<PlayerSpiritVisual>();bool active=spirit&&spirit.enabled;
            if(active)spirit.enabled=false;
            motor.StopForAttack();if(body)body.position=position;motor.transform.position=position;
            if(active)spirit.enabled=true;
        }
        public void Teleport(Vector3 point)
        {
            if(!HasStateAuthority)return;
            Position=receivedPosition=point;lastMoveAt=Time.unscaledTime;
            motor.transform.position=point;body.position=point;motor.StopForAttack();
            RPC_Correct(point);
        }
        static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
        void Update()
        {
            if (!Ready) return;
            SyncBarkStatus();
            SyncFuryStatus();
            RefreshCharacter();
            UpdateLoadoutInput();
            if (IsLocal && !ReturningToLobby && !Health.Dead && Time.unscaledTime >= nextSend)
            {
                nextSend = Time.unscaledTime + .05f; bag.weapons.RefreshAimDirection();
                RPC_Movement(motor.transform.position, motor.Facing, bag.weapons.AimPoint, bag.weapons.WeaponAimRay.direction, body.linearVelocity,
                    motor.MoveInput, (motor.Grounded ? 1 : 0) | (motor.IsDashing ? 2 : 0) | (motor.Crouching ? 4 : 0));
            }
            if (!IsLocal && !died)
            {
                float blend = HasStateAuthority ? 1 : 1 - Mathf.Exp(-Time.unscaledDeltaTime * 22);
                motor.transform.position = Vector3.Lerp(motor.transform.position, Position, blend);
                motor.ApplyNetworkPose(Facing, Move, Velocity, PoseFlags, DashCooldown);
                bag.weapons.AimAt(Aim);
            }
            if (HasStateAuthority)
            {
                HitPoints = Health.Current; Mana = hud.mana.Current; Recovery = bag.economy.HealingPotionEffectRemaining;
                if (Time.unscaledTime >= nextBag) { nextBag = Time.unscaledTime + .1f; PublishBag(); }
            }
            else
            {
                Health.ApplyNetworkHealth(HitPoints); hud.mana.ApplyNetworkValue(Mana);
                bag.economy.ApplyNetworkRecovery(Recovery);
                if (appliedRevision != BagRevision && BagLength > 0 && BagLength <= 4096)
                {
                    var bytes = new byte[BagLength]; for (int i = 0; i < bytes.Length; i++) bytes[i] = BagBytes[i];
                    Applying = true;
                    try
                    {
                        string json = ReadBag(bytes);
                        bag.ApplyNetworkSnapshot(json); appliedRevision = BagRevision; corpse.RefreshNetworkContents();
                        if (IsLocal && !ReturningToLobby) ValleyLoadoutSession.Confirm(json);
                    }
                    finally { Applying = false; }
                }
            }
            if (Health.Dead)
            {
                if (!died)
                {
                    died = true; combat.Cancel(); potion.Deselect(); motor.readInput = false; bag.weapons.readInput = false;
                    motor.StopForAttack(); motor.enabled = false;
                    if (IsLocal) { bag.Close(); bag.weapons.readInput = false; if (spectatorPanel) spectatorPanel.SetActive(true); }
                    corpse.BeginNetworkDeath(HasStateAuthority);
                }
                if (HasStateAuthority) { Position = body.position; Velocity = Vector3.zero; Move = Vector2.zero; }
                else { body.position = Position; motor.transform.position = Position; }
                if (IsLocal) UpdateSpectator();
            }
            if (HasStateAuthority && searchTarget && !CanInspect(searchTarget)) searchTarget = null;
        }
        static string ReadBag(byte[] bytes)
        {
            if (bytes[0] != 0) return Encoding.UTF8.GetString(bytes);
            using var stream = new MemoryStream(bytes, 1, bytes.Length - 1);
            using var packed = new DeflateStream(stream, CompressionMode.Decompress);
            using var reader = new StreamReader(packed, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        void PublishBag()
        {
            if (!LoadoutReady) return;
            string json = bag.CaptureNetworkSnapshot(); if (json == lastBag) return;
            if (IsLocal && !ReturningToLobby) ValleyLoadoutSession.Confirm(json);
            var bytes = Encoding.UTF8.GetBytes(json);
            if (bytes.Length > BagBytes.Length)
            {
                // Full looted bags repeat each item ID in the equipment and placement tables.
                using var stream = new MemoryStream();
                stream.WriteByte(0);
                using (var packed = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Fastest, true))
                    packed.Write(bytes, 0, bytes.Length);
                bytes = stream.ToArray();
                if (bytes.Length > BagBytes.Length) { Debug.LogError("Network inventory capacity exceeded"); return; }
            }
            for (int i = 0; i < bytes.Length; i++) BagBytes.Set(i, bytes[i]);
            BagLength = bytes.Length; BagRevision++; lastBag = json;
        }
        void UpdateSpectator()
        {
            var alive = Players.FindAll(p => p && p.Ready && !p.Health.Dead && p != this);
            if (alive.Count == 0) { if (spectatorLabel) spectatorLabel.text = "생존자 없음  ·  Esc 로비로 나가기"; return; }
            if (Input.GetKeyDown(KeyCode.LeftArrow)) spectatorIndex--;
            if (Input.GetKeyDown(KeyCode.RightArrow)) spectatorIndex++;
            spectatorIndex = (spectatorIndex % alive.Count + alive.Count) % alive.Count;
            view.target = alive[spectatorIndex].motor.transform;
            if (spectatorLabel) spectatorLabel.text = "플레이어 " + alive[spectatorIndex].Object.InputAuthority.PlayerId + " 관전  ·  ← / → 전환";
        }
        public void LeaveMatch() { if (IsLocal && ValleyFusionRoomService.Instance) ValleyFusionRoomService.Instance.LeaveRoom(); }
    }
}

namespace DogLife
{
    // 스냅샷 기준 틱을 함께 보내 수신 간격만큼 지속시간이 늘어나지 않게 합니다.
    public struct ValleyBarkStatus : INetworkStruct
    {
        public int SampleTick, GrantRevision, HitRevision, EndRevision;
        public float Amount, Capacity, ShieldRemaining, GrantAge, SlowRemaining, SlowMultiplier;
        public Vector3 HitPosition;
        public NetworkBool Broken;
    }

    public sealed partial class ValleyNetworkActor
    {
        [Networked] int BarkStartTick { get; set; }
        [Networked] int BarkReleaseTick { get; set; }
        [Networked] TickTimer BarkCooldown { get; set; }
        [Networked] ValleyBarkStatus BarkStatus { get; set; }
        [Networked] TickTimer SwordEnhancementEnds { get; set; }
        internal float SwordEnhancementRemaining => Health && !Health.Dead && !ReturningToLobby
            ? SwordEnhancementEnds.RemainingTime(Runner) ?? 0 : 0;
        internal void GrantSwordEnhancement(float seconds)
        {
            // 방장이 만료 틱을 한 번 확정하고 모든 화면이 같은 잔량으로 오라를 표시합니다.
            if (HasStateAuthority) SwordEnhancementEnds = TickTimer.CreateFromSeconds(Runner, seconds);
        }
        int presentedBarkTick, presentedBarkRelease, resolvedBarkTick;
        ValleyBarkAnimationPreview bark;
        ValleyBarkSlow barkSlow;
        CombatShield barkShield;
        ValleyBarkAnimationPreview BarkSkill => bark ? bark : bark = motor.GetComponent<ValleyBarkAnimationPreview>();
        internal float BarkCooldownRemaining => BarkCooldown.RemainingTime(Runner) ?? 0;
        float BarkElapsed => Mathf.Max(0, (Runner.Tick.Raw - (BarkStartTick - 1)) * Runner.DeltaTime);
        internal void StartBark(int slot) => RPC_StartBark(slot);

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_StartBark(int slot)
        {
            if (BarkStartTick != 0) return;
            if (!Ready || ReturningToLobby || Health.Dead || ActiveSkills.At(slot) != ValleyActiveSkill.DefiantBark
                || !BarkCooldown.ExpiredOrNotRunning(Runner) || WhirlwindStartTick != 0 || SplitBlocksAction
                || BambooBlocksAction || searchTarget || !BarkSkill || !BarkSkill.CanBegin() || !BarkSkill.Begin(0))
            { RPC_RejectBark(); return; }
            BarkStartTick = Runner.Tick.Raw + 1;
            presentedBarkTick = BarkStartTick;
            BarkCooldown = TickTimer.CreateFromSeconds(Runner, BarkSkill.cooldown);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_RejectBark() { if (BarkSkill && BarkStartTick == 0) BarkSkill.Stop(); }

        internal void SyncBark(ValleyBarkAnimationPreview skill)
        {
            if (HasStateAuthority && BarkStartTick != 0)
            {
                if (ReturningToLobby || !skill.CanContinue)
                    BarkStartTick = 0;
                else
                {
                    if (BarkElapsed >= skill.ReleaseTime && resolvedBarkTick != BarkStartTick)
                    {
                        resolvedBarkTick = BarkStartTick;
                        skill.ReleaseAuthority();
                        BarkReleaseTick = Runner.Tick.Raw + 1;
                    }
                    if (BarkElapsed >= skill.Duration) BarkStartTick = 0;
                }
            }
            if (BarkStartTick == 0 || Health.Dead || ReturningToLobby)
            {
                if (presentedBarkTick != 0) skill.Stop();
                presentedBarkTick = 0;
            }
            else
            {
                if (presentedBarkTick != BarkStartTick && skill.Begin(BarkElapsed)) presentedBarkTick = BarkStartTick;
                skill.SetAnticipation(BarkElapsed);
            }
            // 발동을 별도 틱에 보관해 짧은 회복 동작을 놓쳐도 파동을 한 번만 재생합니다.
            if (BarkReleaseTick != 0 && presentedBarkRelease != BarkReleaseTick)
            {
                presentedBarkRelease = BarkReleaseTick;
                float age = Mathf.Max(0, (Runner.Tick.Raw - (BarkReleaseTick - 1)) * Runner.DeltaTime);
                if (!Health.Dead && !ReturningToLobby && age < .55f) skill.ShowRelease(age);
            }
        }

        void SyncBarkStatus()
        {
            if (!barkShield) barkShield = motor.GetComponent<CombatShield>();
            if (!barkSlow) barkSlow = motor.GetComponent<ValleyBarkSlow>();
            if (HasStateAuthority)
            {
                if (Health.Dead || ReturningToLobby) SwordEnhancementEnds = TickTimer.None;
                BarkStatus = new ValleyBarkStatus {
                    SampleTick = Runner.Tick.Raw,
                    Amount = barkShield ? barkShield.Amount : 0, Capacity = barkShield ? barkShield.Capacity : 0,
                    ShieldRemaining = barkShield ? barkShield.Remaining : 0,
                    GrantAge = barkShield ? Mathf.Max(0, Time.time - barkShield.GrantedAt) : 0,
                    GrantRevision = barkShield ? barkShield.GrantRevision : 0,
                    HitRevision = barkShield ? barkShield.HitRevision : 0,
                    EndRevision = barkShield ? barkShield.EndRevision : 0,
                    HitPosition = barkShield ? barkShield.HitPosition : Vector3.zero,
                    Broken = barkShield && barkShield.WasBroken,
                    SlowRemaining = barkSlow ? barkSlow.Remaining : 0,
                    SlowMultiplier = barkSlow ? barkSlow.Multiplier : 1
                };
                return;
            }
            var status = BarkStatus;
            float age = Mathf.Max(0, (Runner.Tick.Raw - status.SampleTick) * Runner.DeltaTime);
            if (barkShield) barkShield.ApplyNetwork(status.Amount, status.Capacity, status.ShieldRemaining - age,
                status.GrantAge + age, status.GrantRevision, status.HitRevision, status.EndRevision, status.HitPosition, status.Broken);
            if (barkSlow) barkSlow.ApplyNetwork(status.SlowMultiplier, status.SlowRemaining - age);
        }

        // 분풀이는 방장이 유효 피격과 종료 시점을 확정하고 막/공격력 상태만 공유합니다.
        [Networked] TickTimer FuryEnds { get; set; }
        [Networked] TickTimer FuryCooldown { get; set; }
        [Networked] float FuryCharge { get; set; }
        [Networked] int FuryHitRevision { get; set; }
        [Networked] Vector3 FuryHitPosition { get; set; }
        ValleyFurySkill fury;
        ValleyFurySkill FurySkill => fury ? fury : fury = motor.GetComponent<ValleyFurySkill>();
        internal float FuryRemaining => FuryEnds.RemainingTime(Runner) ?? 0;
        internal float FuryCooldownRemaining => FuryCooldown.RemainingTime(Runner) ?? 0;
        internal void StartFury(int slot) => RPC_StartFury(slot);

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_StartFury(int slot)
        {
            if (!Ready || ReturningToLobby || Health.Dead || BambooBlocksAction || searchTarget
                || ActiveSkills.At(slot) != ValleyActiveSkill.Fury || !FurySkill || !FurySkill.CanBegin())
            { RPC_RejectFury(); return; }
            FurySkill.BeginAuthority();
            FuryEnds = TickTimer.CreateFromSeconds(Runner, FurySkill.TotalSeconds);
            FuryCooldown = TickTimer.CreateFromSeconds(Runner, FurySkill.cooldown);
            FuryCharge = 0;
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_RejectFury() { if (FurySkill) FurySkill.Reject(); }

        void SyncFuryStatus()
        {
            if (!FurySkill) return;
            if (HasStateAuthority)
            {
                if (Health.Dead || ReturningToLobby || !FurySkill.isActiveAndEnabled)
                { FuryEnds = default; FurySkill.Clear(); }
                FuryCharge = FurySkill.Charge;
                FuryHitRevision = FurySkill.HitRevision;
                FuryHitPosition = FurySkill.HitPosition;
            }
            else FurySkill.ApplyNetwork(FuryCharge, FuryHitRevision, FuryHitPosition);
        }
    }
}
