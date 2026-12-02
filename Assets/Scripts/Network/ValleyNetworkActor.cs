using System;
using System.Collections.Generic;
using System.Text;
using Fusion;
using UnityEngine;

namespace DogLife
{
    // 입력은 소유자에게만 열고, 피해·소지품 변경은 방장이 확정합니다.
    [DefaultExecutionOrder(-200)]
    public sealed class ValleyNetworkActor : NetworkBehaviour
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
        public bool Ready => Object && Object.IsValid;
        public bool Applying { get; private set; }
        public CombatHealth Health => bag.health;
        public PlayerInventory Inventory => bag.inventory;
        public enum Command { Press, Release, Cancel, Weapon, Potion, Drink, Deselect, Move, EquipWeapon, UnequipWeapon, EquipPotion, UnequipPotion, Merge, Drop, Pickup, BossTravel }
        [Networked] public Vector3 Position { get; set; }
        [Networked] public Vector3 Facing { get; set; }
        [Networked] public Vector3 Aim { get; set; }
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
        BasicWeaponCombat combat;
        ValleyPotionUse potion;
        Rigidbody body;
        int appliedRevision = -1, spectatorIndex;
        string lastBag;
        float nextSend, nextBag, lastMoveAt, nextDashAllowed, lastCommandAt;
        int commandsThisSecond;
        bool died;
        Vector3 receivedPosition;
        public void ReportImpact(Vector3 point,Vector3 direction,float power,Color tint,int attacker)
        { if(Object&&Object.IsValid&&HasStateAuthority)RPC_Impact(point,direction,power,tint,attacker); }
        [Rpc(RpcSources.StateAuthority,RpcTargets.All)]
        void RPC_Impact(Vector3 point,Vector3 direction,float power,Color tint,int attacker)
        { if(!HasStateAuthority)ValleyNetworkImpact.Replay(point,direction,power,tint,attacker); }
        public override void Spawned()
        {
            Players.Add(this);
            combat = motor.GetComponent<BasicWeaponCombat>(); potion = motor.GetComponent<ValleyPotionUse>();
            body = motor.GetComponent<Rigidbody>();
            motor.readInput = IsLocal; bag.weapons.readInput = IsLocal;
            body.isKinematic = !IsLocal;
            if (!IsLocal) { motor.movementCamera = null; bag.weapons.aimCamera = null; }
            foreach (var camera in GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var listener in GetComponentsInChildren<AudioListener>(true)) listener.enabled = IsLocal;
            foreach (var canvas in GetComponentsInChildren<Canvas>(true)) canvas.enabled = IsLocal;
            foreach (var raycaster in GetComponentsInChildren<UnityEngine.UI.GraphicRaycaster>(true)) raycaster.enabled = IsLocal;
            if (bag.previewModel) bag.previewModel.gameObject.SetActive(IsLocal);
            view.enabled = IsLocal; view.GetComponent<Camera>().enabled = IsLocal;
            hud.enabled = IsLocal;
            bag.GetComponent<ValleyItemPickup>().enabled = IsLocal;
            if (spectatorPanel) spectatorPanel.SetActive(false);
            if (IsLocal)
            {
                Local = this; bag.BecomeLocalInventory(); bag.economy.BecomeLocalEconomy();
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
        }
        public override void Despawned(NetworkRunner runner, bool hasState)
        { Players.Remove(this); if (Local == this) Local = null; }
        void OnDestroy() { Players.Remove(this); if (Local == this) Local = null; }
        public bool Request(Command command, string id = "", string second = "", int x = 0, int y = 0)
        {
            if (!Ready || Applying) return false;
            if (IsLocal && !Health.Dead) RPC_Command(command, id ?? "", second ?? "", x, y);
            return true;
        }
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_Command(Command command, string id, string second, int x, int y)
        {
            if (Health.Dead || id.Length > 64 || second.Length > 64) return;
            if (Time.unscaledTime - lastCommandAt >= 1) { lastCommandAt = Time.unscaledTime; commandsThisSecond = 0; }
            if (++commandsThisSecond > 60) return;
            Applying = true;
            try
            {
                switch (command)
                {
                    case Command.Press: if (combat.Ready && !potion.IsHolding) { combat.PressAttack(); RPC_Presentation(command, x); } break;
                    case Command.Release: combat.ReleaseAttack(); RPC_Presentation(command, x); break;
                    case Command.Cancel: combat.Cancel(); RPC_Presentation(command, x); break;
                    case Command.Weapon: if (Inventory.SelectSlot(x)) { potion.Deselect(); RPC_Presentation(Command.Deselect, 0); } break;
                    case Command.Potion: if (potion.SelectSlot(x)) RPC_Presentation(command, x); break;
                    case Command.Drink: if (potion.TryDrink()) RPC_Presentation(command, x); break;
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
                else if (command == Command.Release) combat.ReleaseAttack();
                else if (command == Command.Cancel) combat.Cancel();
                else if (command == Command.Potion) potion.SelectSlot(slot);
                else if (command == Command.Drink) potion.TryDrink();
                else if (command == Command.Deselect) potion.Deselect();
            }
            finally { Applying = false; }
        }
        // 이동은 소유자에서 즉시 반응하고 방장은 시간당 이동 거리와 대시 쿨타임을 검사합니다.
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority, Channel = RpcChannel.Unreliable, TickAligned = false)]
        void RPC_Movement(Vector3 position, Vector3 facing, Vector3 aim, Vector3 velocity, Vector2 move, int flags)
        {
            if (Health.Dead || !Finite(position) || !Finite(aim) || !Finite(facing) || !Finite(velocity)) return;
            float now = Time.unscaledTime, elapsed = Mathf.Clamp(now - lastMoveAt, .01f, .35f);
            bool dash = (flags & 2) != 0;
            if (dash && (PoseFlags & 2) == 0)
            {
                if (now + .12f < nextDashAllowed) { RPC_Correct(Position); return; }
                nextDashAllowed = now + motor.dashCooldown;
            }
            float maximum = Mathf.Max(motor.moveSpeed, motor.dashSpeed) * elapsed + 1.2f;
            if ((position - receivedPosition).sqrMagnitude > maximum * maximum) { RPC_Correct(Position); return; }
            Position = receivedPosition = position; Facing = facing.normalized; Aim = aim;
            Velocity = Vector3.ClampMagnitude(velocity, motor.dashSpeed + 15); Move = Vector2.ClampMagnitude(move, 1);
            PoseFlags = flags & 7; DashCooldown = Mathf.Max(0, nextDashAllowed - now); lastMoveAt = now;
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_Correct(Vector3 position)
        {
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
            if (IsLocal && !Health.Dead && Time.unscaledTime >= nextSend)
            {
                nextSend = Time.unscaledTime + .05f; bag.weapons.RefreshAimDirection();
                RPC_Movement(motor.transform.position, motor.Facing, bag.weapons.AimPoint, body.linearVelocity,
                    motor.MoveInput, (motor.Grounded ? 1 : 0) | (motor.IsDashing ? 2 : 0) | (motor.Crouching ? 4 : 0));
            }
            if (!IsLocal)
            {
                float blend = HasStateAuthority ? 1 : 1 - Mathf.Exp(-Time.unscaledDeltaTime * 22);
                motor.transform.position = Vector3.Lerp(motor.transform.position, Position, blend);
                motor.ApplyNetworkPose(Facing, Move, PoseFlags, DashCooldown);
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
                    try { bag.ApplyNetworkSnapshot(Encoding.UTF8.GetString(bytes)); appliedRevision = BagRevision; }
                    finally { Applying = false; }
                }
            }
            if (Health.Dead)
            {
                if (!died)
                {
                    died = true; combat.Cancel(); potion.Deselect(); motor.readInput = false; bag.weapons.readInput = false;
                    motor.StopForAttack(); body.isKinematic = true;
                    motor.GetComponent<CapsuleCollider>().enabled=false;
                    motor.GetComponent<ShibaParticleAnimation>().BeginDeath();
                    if (IsLocal) { bag.Close(); if (spectatorPanel) spectatorPanel.SetActive(true); }
                }
                if (IsLocal) UpdateSpectator();
            }
        }
        void PublishBag()
        {
            string json = bag.CaptureNetworkSnapshot(); if (json == lastBag) return;
            var bytes = Encoding.UTF8.GetBytes(json);
            if (bytes.Length > 4096) { Debug.LogError("Network inventory capacity exceeded"); return; }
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
