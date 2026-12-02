#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyFusionRoomService
    {
        // 개발 빌드의 두 프로세스 검증용입니다. 일반 빌드에는 파일 제어 경로가 포함되지 않습니다.
        static bool probeJoined;
        string probePath, probeCommand;
        float nextProbe;
        IEnumerator Start()
        {
            var args = Environment.GetCommandLineArgs();
            int probe = Array.IndexOf(args, "-valleyProbe"), join = Array.IndexOf(args, "-valleyJoin");
            if (probe >= 0 && probe + 1 < args.Length) probePath = args[probe + 1];
            yield return null;
            if (!probeJoined && join >= 0 && join + 1 < args.Length) {probeJoined=true;JoinRoom(args[join + 1], "");}
        }
        [Serializable] sealed class ProbeState
        {
            public string scene, status, error;
            public bool inRoom, match;
            public float scale;
            public ProbePlayer[] players;
            public int drops; public Vector3[] dropPositions; public float bossHealth; public int bossTarget; public Vector3 bossPosition; public bool beam;
            public string command;
        }
        [Serializable] sealed class ProbePlayer
        { public int id, weapons, potions; public bool local, dead; public float hp; public Vector3 position; public string equipped; public string[] items; public bool spectating; }
        [Serializable] sealed class ProbeCommand
        { public string nonce, kind, id; public int slot; public Vector3 position, aim; }
        void TickProbe()
        {
            if (string.IsNullOrEmpty(probePath) || Time.unscaledTime < nextProbe) return;
            nextProbe = Time.unscaledTime + .3f;
            string error = "";
            try
            {
                var actor = ValleyNetworkActor.Local;
                if (File.Exists(probePath + ".command"))
                {
                    var command = JsonUtility.FromJson<ProbeCommand>(File.ReadAllText(probePath + ".command"));
                    if (command != null && command.nonce != probeCommand)
                    {
                        probeCommand = command.nonce;
                        if (command.kind == "leave") LeaveRoom();
                        if (actor)
                        {
                            if (command.kind == "boss") actor.Request(ValleyNetworkActor.Command.BossTravel);
                            if (command.kind == "weapon") actor.Request(ValleyNetworkActor.Command.Weapon, x: command.slot);
                            if (command.kind == "equip") actor.Request(ValleyNetworkActor.Command.EquipWeapon, id: command.id, x: command.slot);
                            if (command.kind == "drop") actor.Request(ValleyNetworkActor.Command.Drop, id: command.id);
                            if (command.kind == "pickup") actor.Request(ValleyNetworkActor.Command.Pickup, x: command.slot);
                            if (command.kind == "potion") actor.Request(ValleyNetworkActor.Command.Potion, x: command.slot);
                            if (command.kind == "drink") actor.Request(ValleyNetworkActor.Command.Drink);
                            if (command.kind == "press") actor.Request(ValleyNetworkActor.Command.Press);
                            if (command.kind == "release") actor.Request(ValleyNetworkActor.Command.Release);
                            if (command.kind == "damage") actor.Health.Damage(1);
                            if (command.kind == "aim") { actor.bag.weapons.AimAt(command.aim); actor.view.yaw = Quaternion.LookRotation(command.aim-actor.view.transform.position).eulerAngles.y; }
                            if (command.kind == "move") { actor.motor.readInput=false;actor.motor.movementCamera=null;actor.motor.MoveInput=new Vector2(command.position.x,command.position.z); }
                        }
                    }
                }
            }
            catch(Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
            var boss=FindFirstObjectByType<ValleyNetworkBoss>();
            var state = new ProbeState { scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, status = Status,
                inRoom = InRoom, match = MatchStarted, scale = Time.timeScale, drops = ValleyWorldItem.ActiveItems.Count,dropPositions=ValleyWorldItem.ActiveItems.Select(i=>i.transform.position).ToArray(),bossHealth=boss&&boss.Object&&boss.Object.IsValid?boss.Health:0,bossTarget=boss&&boss.Object&&boss.Object.IsValid?boss.Target:0,bossPosition=boss?boss.transform.position:Vector3.zero,beam=boss&&boss.encounter.laser.beam.enabled, error = error, command = probeCommand,
                players = ValleyNetworkActor.Players.Where(p=>p&&p.Ready).Select(p=>new ProbePlayer { id=p.Object.InputAuthority.PlayerId, local=p.IsLocal,
                    hp=p.Health.Current,dead=p.Health.Dead,position=p.motor.transform.position,weapons=p.Inventory.OwnedWeapons.Count,potions=p.bag.economy.HealingPotions,
                    equipped=p.Inventory.EquippedWeapon?p.Inventory.EquippedWeapon.name:"",items=Enumerable.Range(0,p.Inventory.OwnedWeapons.Count).Select(i=>p.Inventory.GetInstanceId(i)).ToArray(),spectating=p.spectatorPanel&&p.spectatorPanel.activeSelf }).ToArray() };
            try { File.WriteAllText(probePath, JsonUtility.ToJson(state)); } catch(IOException) { }
        }
    }
}
#endif
