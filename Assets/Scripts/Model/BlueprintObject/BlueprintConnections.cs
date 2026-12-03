using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Model.Game;
using Newtonsoft.Json.Linq;

namespace Assets.Scripts.Model.BlueprintObject
{
    internal enum BlueprintConnectionKind { Signal, Joint }

    [Flags]
    internal enum BearingDirection { None = 0, Forward = 1, Reverse = 2, Both = Forward | Reverse }

    internal readonly struct BlueprintConnection
    {
        public ChildScript Source { get; }
        public ChildScript Target { get; }
        public BlueprintConnectionKind Kind { get; }
        public BearingDirection Direction { get; }

        public BlueprintConnection(ChildScript source, ChildScript target, BlueprintConnectionKind kind,
            BearingDirection direction)
        {
            Source = source;
            Target = target;
            Kind = kind;
            Direction = direction;
        }
    }

    internal static class BlueprintConnections
    {
        public static List<BlueprintConnection> Read(BlueprintScript blueprint)
        {
            ChildScript[] parts = Parts(blueprint).ToArray();

            var controllerIds = new Dictionary<int, ChildScript>();
            var jointIds = new Dictionary<int, ChildScript>();
            foreach (ChildScript part in parts)
            {
                if (TryGetId(part.Controller?["id"], out int id))
                    RegisterId(controllerIds, id, part);
                if (part is JointScript joint)
                    RegisterId(jointIds, joint.Id, part);
            }

            var connections = new List<BlueprintConnection>();
            var seen = new Dictionary<(ChildScript, ChildScript, BlueprintConnectionKind), int>();
            foreach (ChildScript part in parts)
            {
                if (part.Controller == null)
                    continue;

                AddConnections(part, part.Controller["controllers"], controllerIds, BlueprintConnectionKind.Signal,
                    BearingDirection.None, connections, seen);
                AddConnections(part, part.Controller["joints"], jointIds, BlueprintConnectionKind.Joint,
                    BearingDirection.Forward, connections, seen);
                AddConnections(part, part.Controller["steering"], jointIds, BlueprintConnectionKind.Joint,
                    BearingDirection.Both, connections, seen);
            }

            return connections;
        }

        private static void RegisterId(Dictionary<int, ChildScript> ids, int id, ChildScript part)
        {
            if (!ids.TryAdd(id, part))
                ids[id] = null;
        }

        private static void AddConnections(ChildScript from, JToken references, Dictionary<int, ChildScript> ids,
            BlueprintConnectionKind kind, BearingDirection defaultDirection, List<BlueprintConnection> edges,
            Dictionary<(ChildScript, ChildScript, BlueprintConnectionKind), int> seen)
        {
            foreach (JToken reference in References(references))
                AddConnection(from, reference, ids, kind, defaultDirection, edges, seen);
        }

        private static void AddConnection(ChildScript from, JToken reference, Dictionary<int, ChildScript> ids,
            BlueprintConnectionKind kind, BearingDirection defaultDirection, List<BlueprintConnection> edges,
            Dictionary<(ChildScript, ChildScript, BlueprintConnectionKind), int> seen)
        {
            if (!TryGetReferenceId(reference, out int value) || !ids.TryGetValue(value, out ChildScript to) || to == null)
                return;
            BearingDirection direction = defaultDirection;
            if (defaultDirection != BearingDirection.Both && ReadReverse((reference as JObject)?["reverse"]) is bool reverse)
                direction = reverse ? BearingDirection.Reverse : BearingDirection.Forward;

            var key = (from, to, kind);
            if (seen.TryGetValue(key, out int index))
            {
                // Steering options describe travel limits. The joint reference holds the saved orientation.
                if (defaultDirection == BearingDirection.Both)
                    return;
                direction |= edges[index].Direction;
                edges[index] = new BlueprintConnection(from, to, kind, direction);
            }
            else
            {
                seen.Add(key, edges.Count);
                edges.Add(new BlueprintConnection(from, to, kind, direction));
            }
        }

        internal static IEnumerable<ChildScript> Parts(BlueprintScript blueprint) =>
            blueprint.Bodies.SelectMany(body => body.Childs).Concat<ChildScript>(blueprint.Joints)
                .Where(part => part != null);

        internal static HashSet<int> UsedIds(BlueprintScript blueprint)
        {
            var ids = new HashSet<int>();
            foreach (ChildScript part in Parts(blueprint))
            {
                if (part is JointScript joint)
                    ids.Add(joint.Id);
                if (part.Controller == null)
                    continue;
                foreach (JProperty property in part.Controller.Descendants().OfType<JProperty>())
                    if (property.Name == "id" && TryGetId(property.Value, out int id))
                        ids.Add(id);
                foreach (JToken reference in References(part.Controller["controllers"])
                    .Concat(References(part.Controller["joints"])).Concat(References(part.Controller["steering"])))
                    if (TryGetReferenceId(reference, out int referenceId))
                        ids.Add(referenceId);
            }
            return ids;
        }

        internal static int AllocateId(HashSet<int> ids)
        {
            int id = 1;
            while (!ids.Add(id))
                id++;
            return id;
        }

        internal static bool IsBearing(ChildScript part)
        {
            PartData metadata = (part.shape as Part)?.partData;
            return part is JointScript && (metadata?.Bearing != null ||
                metadata?.Spring?.Bearing == true || metadata?.SurvivalSpring?.Bearing == true);
        }

        internal static IEnumerable<JToken> References(JToken value)
        {
            if (value is JArray array)
            {
                foreach (JToken entry in array)
                    yield return entry;
            }
            else if (value != null && value.Type != JTokenType.Null)
            {
                yield return value;
            }
        }

        internal static bool? ReadReverse(JToken value) => value?.Type switch
        {
            JTokenType.Boolean => value.Value<bool>(),
            JTokenType.Integer or JTokenType.Float => value.Value<double>() != 0,
            _ => null
        };

        internal static bool TryGetReferenceId(JToken reference, out int id) =>
            TryGetId(reference is JObject record ? record["id"] : reference, out id);

        internal static bool TryGetId(JToken token, out int id)
        {
            id = 0;
            return token?.Type == JTokenType.Integer && int.TryParse(token.ToString(), out id);
        }
    }
}
