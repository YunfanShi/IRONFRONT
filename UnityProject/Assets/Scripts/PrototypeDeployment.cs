using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Deployment choices follow main: base, held objectives, an available
    // squadmate, and an empty friendly vehicle. The host re-evaluates them.
    public static class PrototypeDeployment
    {
        public readonly struct Location
        {
            public readonly string Id;
            public readonly string Name;
            public readonly Vector2 Center;
            public readonly bool Available;
            public readonly bool Hazard;
            public readonly string Reason;
            public readonly string Kind;
            public readonly int VehicleIndex;
            public readonly bool Leader;
            public readonly float Health;
            public readonly Transform Actor;

            public Location(string id, string name, Vector2 center, bool available,
                bool hazard, string reason, string kind, int vehicleIndex = -1, bool leader = false, float health = -1f, Transform actor = null)
            {
                Id = id;
                Name = name;
                Center = center;
                Available = available;
                Hazard = hazard;
                Reason = reason;
                Kind = kind;
                VehicleIndex = vehicleIndex;
                Leader = leader; Health = health; Actor = actor;
            }
        }

        public static List<Location> GetLocations(PrototypeRuntime game,
            PrototypeTeam team, bool includeVehicles, PrototypeRemotePlayer requester = null)
        {
            var locations = new List<Location>();
            Vector2 home = team == PrototypeTeam.Blue ?
                PrototypeLayout.BlueBase : PrototypeLayout.RedBase;
            locations.Add(new Location("BASE", "主基地", home,
                true, false, "安全部署", "base"));
            int squadIndex = requester != null ? requester.DeploymentSquad : game.DeploymentSquad;
            if (game.Player != null && game.Player.Team == team && game.DeploymentSquad == squadIndex)
            {
                if (game.LocalBeacon(out var beacon))
                    AddBeacon(game,locations,team,requester == null ? "BEACON" : "RALLY-"+game.LocalDeploymentId,beacon);
                if (requester != null)
                    AddMember(game, locations, team, "ALLY-"+game.LocalDeploymentId,game.Frontend.PlayerName,
                        game.Player.transform,game.Player.Alive,game.Player.CurrentVehicle != null,game.Player.Health);
            }
            foreach (var peer in game.RemotePlayers)
            {
                if (!peer.IsConnected || peer.Team != team || peer.DeploymentSquad != squadIndex) continue;
                if (peer.BeaconAvailable)
                    AddBeacon(game,locations,team,peer == requester ? "BEACON" : "RALLY-"+peer.Id,peer.BeaconPosition);
                if (peer != requester)
                    AddMember(game,locations,team,"ALLY-"+peer.Id,game.DeploymentName(peer.Id),
                        peer.transform,peer.Alive,peer.Vehicle != null,peer.Health);
            }
            foreach (PrototypeCapturePoint point in game.Match.Points)
            {
                Vector2 center = point.Definition.Position;
                bool owned = point.Owner == team;
                bool hazard = point.Contested || ThreatNear(game, team, center);
                int sector = game.Match.Points.IndexOf(point);
                bool locked = game.Match.Mode == PrototypeGameMode.Breakthrough && sector > game.Match.SectorIndex + (team == PrototypeTeam.Red ? 1 : 0);
                locations.Add(new Location(point.Definition.Id,
                    point.Definition.ChineseName,
                    center, owned && !locked, hazard,
                    locked ? "战区尚未开放" : !owned ? (point.Owner.HasValue ? "敌方控制" : "尚未占领") :
                    hazard ? "交战中 · 外围部署" : "安全部署", "point"));
            }
            PrototypeCommander commander = team == PrototypeTeam.Blue ?
                game.BlueCommander : game.RedCommander;
            if (commander.Squads.Count > 0)
                foreach (PrototypeBot member in commander.Squads[Mathf.Clamp(squadIndex,0,commander.Squads.Count-1)].Members)
                {
                    int index = game.Bots.IndexOf(member);
                    bool available = member.Alive && !member.IsPassenger &&
                        member.TacticalState != PrototypeTacticalState.Engage &&
                        member.TacticalState != PrototypeTacticalState.SeekCover &&
                        member.TacticalState != PrototypeTacticalState.InCover &&
                        member.TacticalState != PrototypeTacticalState.Search &&
                        !ThreatNear(game, team, member.MapPosition);
                    bool leader = member == commander.Squads[Mathf.Clamp(squadIndex,0,commander.Squads.Count-1)].Members[0];
                    locations.Add(new Location("SQUAD-" + index,
                        member.DisplayName, member.MapPosition, available,
                        !available, !member.Alive ? "队友阵亡" :
                        member.IsPassenger ? "队友在载具中" :
                        available ? (leader ? "队长 · 加速部署" : "可跟随部署") : "队友正在交战", "squad", leader:leader, health:member.Health, actor:member.transform));
                }
            if (includeVehicles)
                for (int i = 0; i < game.Vehicles.Count; i++)
                {
                    IPrototypeVehicle vehicle = game.Vehicles[i];
                    if (vehicle.Team != team) continue;
                    bool threatened = vehicle.Alive &&
                        ThreatNear(game, team, vehicle.MapPosition);
                    bool airborne = vehicle is PrototypeCombinedArmsVehicle aircraft &&
                        aircraft.Altitude >= 3f;
                    int seatCount = vehicle is IPrototypeSeatedVehicle seated ?
                        seated.SeatCount : 1;
                    for (int seat = 0; seat < seatCount; seat++)
                    {
                        bool occupied = vehicle is IPrototypeSeatedVehicle seats ?
                            seats.GetSeatOccupant(seat) != null : vehicle.Occupant != null;
                        bool available = vehicle.Alive && !occupied &&
                            !threatened && !airborne;
                        string seatName = vehicle is IPrototypeSeatedVehicle named ?
                            named.GetSeatName(seat) : "DRIVER";
                        locations.Add(new Location("VEHICLE-" + i + "-" + seat,
                            vehicle.VehicleName + " · " + SeatLabel(seatName), vehicle.MapPosition,
                            available, threatened, !vehicle.Alive ? "载具已被击毁" :
                            airborne ? "载具仍在空中" : threatened ?
                            "载具正在交战" : occupied ? "座位已占用" : "座位空闲", "vehicle", i, actor:vehicle.VehicleTransform));
                    }
                }
            return locations;
        }

        public const float WaveSeconds = 7.5f;
        public const float LeaderBonus = 5f;

        private static void AddBeacon(PrototypeRuntime game, List<Location> list, PrototypeTeam team, string id, Vector2 pos)
        {
            bool danger = ThreatNear(game, team, pos);
            list.Add(new Location(id,id == "BEACON" ? "我的复活信标" : "小队复活信标",pos,!danger,danger,
                danger ? "附近有敌军" : "单次使用","beacon"));
        }

        private static void AddMember(PrototypeRuntime game, List<Location> list, PrototypeTeam team, string id, string name,
            Transform actor, bool alive, bool seated, float health)
        {
            var pos = new Vector2(actor.position.x,actor.position.z);
            bool danger = alive && !seated && ThreatNear(game,team,pos);
            list.Add(new Location(id,name,pos,alive && !seated && !danger,danger,
                !alive ? "队友倒地或阵亡" : seated ? "队友在载具中" : danger ? "队友正在交战" : "可跟随部署",
                "squad",health:health,actor:actor));
        }

        public static float Remaining(float wave, Location location) =>
            Mathf.Max(0f,wave-(location.Leader && location.Available ? LeaderBonus : 0f));

        internal static void ConsumeRally(PrototypeRuntime game,string id,PrototypeRemotePlayer requester = null)
        {
            if (id == "BEACON")
            {
                if (requester != null) requester.ConsumeBeacon(); else game.Player.ConsumeBeacon();
            }
            else if (id != null && id.StartsWith("RALLY-") && int.TryParse(id.Substring(6),out int owner))
            {
                if (owner == game.LocalDeploymentId) game.Player.ConsumeBeacon();
                else game.RemotePlayers.Find(r => r.Id == owner)?.ConsumeBeacon();
            }
        }

        private static readonly string[] BlockedReasons = {
            "", "交战中 · 外围部署", "敌方控制", "队友正在交战", "队友阵亡", "队友在载具中", "座位已占用", "战区尚未开放",
            "尚未占领", "附近有敌军", "暂不可用", "载具正在交战", "载具已被击毁", "载具仍在空中", "队友倒地或阵亡"
        };
        internal static int NetworkCode(Location l)
        {
            if (l.Available) return l.Hazard ? 1 : 0;
            int code = System.Array.IndexOf(BlockedReasons, l.Reason);
            return code >= 2 ? code : 10;
        }
        internal static string NetworkReason(int code, Location l) =>
            code == 0 ? (l.Kind == "squad" ? l.Leader ? "队长 · 加速部署" : "可跟随部署" : l.Kind == "vehicle" ? "座位空闲" : l.Kind == "beacon" ? "单次使用" : "安全部署") :
            BlockedReasons[Mathf.Clamp(code,1,BlockedReasons.Length-1)];

        private static string SeatLabel(string name)
        {
            if (name.StartsWith("PASSENGER ")) return "乘员 " + name.Substring(10);
            return name switch { "DRIVER" => "驾驶位", "PILOT" => "飞行员", "GUNNER" => "炮手位", _ => name };
        }

        // Returns the same checked location that was used to choose a safe
        // position. Call this only on the authoritative Unity host.
        public static bool TryResolve(PrototypeRuntime game, PrototypeTeam team,
            string id, bool includeVehicles, out Vector2 position,
            out IPrototypeVehicle vehicle, float wave = 0f, PrototypeRemotePlayer requester = null)
        {
            position = Vector2.zero;
            vehicle = null;
            // Historical callers used VEHICLE-{id} for the driver seat.
            if (id != null && id.StartsWith("VEHICLE-") && id.Split('-').Length == 2)
                id += "-0";
            Location? selected = null;
            foreach (Location location in GetLocations(game, team, includeVehicles, requester))
                if (location.Id == id) { selected = location; break; }
            if (!selected.HasValue || !selected.Value.Available || Remaining(wave,selected.Value)>0f ||
                game.Match.Winner.HasValue) return false;
            Location choice = selected.Value;
            if (choice.Kind == "vehicle")
            {
                string[] parts = id.Split('-');
                if (parts.Length != 3 || !int.TryParse(parts[1], out int index) ||
                    !int.TryParse(parts[2], out int seat) ||
                    index < 0 || index >= game.Vehicles.Count) return false;
                vehicle = game.Vehicles[index];
                position = choice.Center;
                bool empty = vehicle is IPrototypeSeatedVehicle seats ?
                    seat >= 0 && seat < seats.SeatCount && seats.GetSeatOccupant(seat) == null :
                    seat == 0 && vehicle.Occupant == null;
                return vehicle.Alive && empty && vehicle.Team == team;
            }
            int attempts = choice.Kind == "base" ? 25 : 72;
            for (int i = 0; i < attempts; i++)
            {
                float angle = i * Mathf.PI / 12f;
                float radius = choice.Kind == "base" ?
                    (i == 0 ? 0f : 4f + (i - 1) / 8 * 3f) :
                    choice.Kind == "squad" || choice.Kind == "beacon" ? 3f + i / 24 * 2f :
                    choice.Hazard ? 42f + i / 24 * 20f : 6f + i / 24 * 12f;
                Vector2 candidate = choice.Kind == "base" && i == 0 ? choice.Center :
                    choice.Center + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                if (PrototypeLayout.Collides(candidate, 1.3f) ||
                    Occupied(game, candidate) ||
                    (choice.Kind != "base" && choice.Kind != "squad" &&
                     ThreatNear(game, team, candidate))) continue;
                position = candidate;
                return true;
            }
            return false;
        }

        private static bool Occupied(PrototypeRuntime game, Vector2 position)
        {
            foreach (IPrototypeVehicle vehicle in game.Vehicles)
                if (vehicle.Alive &&
                    !(vehicle is IPrototypeAircraftVehicle aircraft && aircraft.IsAircraft &&
                        aircraft.Altitude > 3f) && Vector2.Distance(vehicle.MapPosition, position) <
                    (vehicle is PrototypeCombinedArmsVehicle combined ? combined.Clearance :
                    vehicle is PrototypeTankVehicle ? 3.5f : 2.1f) + 1f)
                    return true;
            foreach (PrototypeBot bot in game.Bots)
                if (bot.Alive && !bot.IsPassenger &&
                    Vector2.Distance(bot.MapPosition, position) < 1.5f) return true;
            foreach (PrototypeRemotePlayer remote in game.RemotePlayers)
                if (remote.Alive && Vector2.Distance(remote.MapPosition, position) < 1.5f)
                    return true;
            if (game.Player != null && game.Player.Alive &&
                Vector2.Distance(game.Player.MapPosition, position) < 1.5f) return true;
            return false;
        }

        private static bool ThreatNear(PrototypeRuntime game, PrototypeTeam team,
            Vector2 position)
        {
            bool SoldierThreat(Vector2 enemy) =>
                Vector2.Distance(enemy, position) < 65f &&
                (Vector2.Distance(enemy, position) < 30f ||
                 !PrototypeLayout.LineBlocked(enemy, position));
            foreach (PrototypeBot bot in game.Bots)
                if (bot.Alive && bot.Team != team && SoldierThreat(bot.MapPosition))
                    return true;
            foreach (PrototypeRemotePlayer remote in game.RemotePlayers)
                if (remote.Alive && remote.Team != team && SoldierThreat(remote.MapPosition))
                    return true;
            if (game.Player != null && game.Player.Alive && game.Player.Team != team &&
                SoldierThreat(game.Player.MapPosition)) return true;
            foreach (IPrototypeVehicle vehicle in game.Vehicles)
                if (vehicle.Alive && vehicle.Team != team &&
                    Vector2.Distance(vehicle.MapPosition, position) < 100f &&
                    !PrototypeLayout.LineBlocked(vehicle.MapPosition, position))
                    return true;
            return false;
        }
    }
}
