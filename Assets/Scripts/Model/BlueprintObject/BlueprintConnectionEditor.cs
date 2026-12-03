using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Model.Game;
using Assets.Scripts.Operations;
using Newtonsoft.Json.Linq;
using static Assets.Scripts.Model.BlueprintObject.BlueprintConnections;

namespace Assets.Scripts.Model.BlueprintObject
{
    internal static class BlueprintConnectionEditor
    {
        public static bool HasPort(ChildScript part)
        {
            PartData metadata = Metadata(part);
            return IsBearing(part) || IsDriverSeat(metadata) ||
                CanSendSignal(part, metadata) || CanReceiveSignal(part, metadata);
        }

        public static bool Connect(BlueprintScript blueprint, ChildScript source, ChildScript target, out string message)
        {
            if (!InBlueprint(blueprint, source, target))
                return Fail("请在当前蓝图中选择连线的两端。", out message);
            if (Read(blueprint).Any(edge => edge.Source == source && edge.Target == target))
                return Fail("这两个端点已经连接。", out message);

            PartData sourcePart = Metadata(source);
            PartData targetPart = Metadata(target);
            bool sequence = IsSequence(sourcePart);
            bool bearing = IsBearing(target);
            if (bearing)
            {
                if (!sequence && !IsEngine(sourcePart) && !IsDriverSeat(sourcePart) &&
                    !References(source.Controller?["joints"]).Any())
                    return Fail("请选择能驱动轴承的引擎、控制器或驾驶座作为起点。", out message);
            }
            else if (!CanSendSignal(source, sourcePart) || !CanReceiveSignal(target, targetPart) ||
                (sequence && !IsPiston(targetPart) && target.shape?.mod == null))
            {
                return Fail(sequence ? "控制器可将序列输出接到轴承或活塞。" : "这两个零件没有可配对的信号端口。", out message);
            }

            JObject outgoing = CopyController(source);
            var ids = UsedIds(blueprint);
            if (!EnsureControllerId(blueprint, source, outgoing, ids, out int sourceId))
                return Fail("起点的连线 ID 无法解析或与其他零件重复。", out message);

            JObject incoming = null;
            int targetId;
            if (bearing)
            {
                targetId = ((JointScript)target).Id;
                if (blueprint.Joints.Any(joint => joint != null && joint != target && joint.Id == targetId))
                    return Fail("这个轴承的关节 ID 与其他关节重复。", out message);
            }
            else if (source == target)
            {
                targetId = sourceId;
            }
            else
            {
                incoming = CopyController(target);
                if (!EnsureControllerId(blueprint, target, incoming, ids, out targetId))
                    return Fail("终点的连线 ID 无法解析或与其他零件重复。", out message);
            }

            var reference = new JObject { ["id"] = targetId };
            if (bearing)
                reference["reverse"] = false;

            if (sequence)
            {
                reference["index"] = NextSequenceIndex(outgoing);
                reference["frames"] = DefaultFrames(bearing ? "targetAngle" : "setting");
                if (bearing)
                {
                    reference["startAngle"] = 0;
                    reference["endAngle"] = 0;
                }
                if (outgoing["playMode"] == null || outgoing["playMode"].Type == JTokenType.Null)
                    outgoing["playMode"] = 0;
                if (outgoing["timePerFrame"] == null || outgoing["timePerFrame"].Type == JTokenType.Null)
                    outgoing["timePerFrame"] = 1d;
            }
            else if (!bearing && (blueprint.SourceBlueprint?.Version ?? 3) < 4)
            {
                reference["index"] = 0;
            }

            Append(outgoing, bearing ? "joints" : "controllers", reference);
            ApplyControllerChange("连接零件", source, outgoing, incoming != null ? target : null, incoming);
            message = "已连接";
            return true;
        }

        public static bool Disconnect(BlueprintScript blueprint, ChildScript source, ChildScript target, out string message)
        {
            if (!InBlueprint(blueprint, source, target) || source.Controller == null)
                return Fail("请在当前蓝图中选择连线的两端。", out message);

            var links = Read(blueprint).Where(edge => edge.Source == source && edge.Target == target).ToArray();
            if (links.Length == 0)
                return Fail("起点到这个零件没有连线。", out message);

            JObject draft = CopyController(source);
            if (links.Any(edge => edge.Kind == BlueprintConnectionKind.Signal) &&
                TryGetId(target.Controller?["id"], out int id))
                Remove(draft, "controllers", id);
            if (target is JointScript joint && links.Any(edge => edge.Kind == BlueprintConnectionKind.Joint))
            {
                Remove(draft, "joints", joint.Id);
                Remove(draft, "steering", joint.Id);
            }
            ApplyControllerChange("断开连线", source, draft);
            message = "已断开";
            return true;
        }

        public static bool Reverse(BlueprintScript blueprint, ChildScript source, ChildScript target, out string message)
        {
            if (!InBlueprint(blueprint, source, target) || !IsBearing(target))
                return Fail("请对准已连接的轴承。", out message);
            if (!Read(blueprint).Any(edge => edge.Source == source && edge.Target == target &&
                edge.Kind == BlueprintConnectionKind.Joint))
                return Fail("起点没有连接这个轴承。", out message);

            JObject draft = CopyController(source);
            int id = ((JointScript)target).Id;
            JToken[] refs = References(draft["joints"]).Where(token => Matches(token, id)).ToArray();
            bool reversed = !(ReadReverse((refs.FirstOrDefault() as JObject)?["reverse"]) ?? false);
            if (refs.Length == 0)
                Append(draft, "joints", new JObject { ["id"] = id, ["reverse"] = reversed });

            foreach (JToken reference in refs)
            {
                if (reference is JObject settings)
                {
                    settings["reverse"] = settings["reverse"]?.Type switch
                    {
                        JTokenType.Integer => new JValue(reversed ? 1 : 0),
                        JTokenType.Float => new JValue(reversed ? 1d : 0d),
                        _ => new JValue(reversed)
                    };
                }
                else
                {
                    reference.Replace(new JObject { ["id"] = id, ["reverse"] = reversed });
                }
            }

            ApplyControllerChange("切换轴承旋向", source, draft);
            message = reversed ? "轴承已设为反向" : "轴承已设为正向";
            return true;
        }

        private static bool InBlueprint(BlueprintScript blueprint, ChildScript source, ChildScript target) =>
            blueprint != null && source != null && target != null &&
            source.GetComponentInParent<BlueprintScript>() == blueprint &&
            target.GetComponentInParent<BlueprintScript>() == blueprint;

        private static void ApplyControllerChange(string label, ChildScript source, JObject after,
            ChildScript target = null, JObject targetAfter = null)
        {
            JObject before = (JObject)source.Controller?.DeepClone();
            JObject targetBefore = (JObject)target?.Controller?.DeepClone();
            void Apply(JObject sourceState, JObject targetState)
            {
                var sourceCopy = (JObject)sourceState?.DeepClone();
                var targetCopy = (JObject)targetState?.DeepClone();
                source.Controller = sourceCopy;
                if (target != null)
                    target.Controller = targetCopy;
            }

            OperationInvoker.DoOperation(new GenericOperation(
                () => Apply(after, targetAfter),
                () => Apply(before, targetBefore)), label);
        }

        private static JObject CopyController(ChildScript part)
        {
            if (part.Controller != null)
                return (JObject)part.Controller.DeepClone();
            var controller = new JObject();
            PartData metadata = Metadata(part);
            if (metadata?.Logic != null)
                controller["mode"] = 0;
            if (metadata?.Timer != null)
            {
                controller["seconds"] = 0;
                controller["ticks"] = 0;
            }
            return controller;
        }

        private static bool Fail(string error, out string message)
        {
            message = error;
            return false;
        }

        private static bool EnsureControllerId(BlueprintScript blueprint, ChildScript part, JObject data,
            HashSet<int> used, out int id)
        {
            if (data["id"] is JToken current && current.Type != JTokenType.Null)
            {
                if (!TryGetId(current, out id))
                    return false;
                int existing = id;
                return !Parts(blueprint).Any(other => other != part &&
                    TryGetId(other.Controller?["id"], out int otherId) && otherId == existing);
            }
            id = AllocateId(used);
            data["id"] = id;
            return true;
        }

        private static int NextSequenceIndex(JObject source)
        {
            var used = new HashSet<int>();
            foreach (JObject reference in References(source["joints"]).Concat(References(source["controllers"])).OfType<JObject>())
                if (TryGetId(reference["index"], out int index))
                    used.Add(index);
            int next = 0;
            while (used.Contains(next))
                next++;
            return next;
        }

        private static JArray DefaultFrames(string key)
        {
            // A controller has its starting setting followed by ten animation steps.
            var frames = new JArray();
            for (int frame = 0; frame <= 10; frame++)
                frames.Add(new JObject { [key] = 0 });
            return frames;
        }

        private static void Append(JObject controller, string key, JObject reference)
        {
            if (controller[key] is JArray array)
                array.Add(reference);
            else
                controller[key] = new JArray(References(controller[key]).Select(entry => entry.DeepClone()).Append(reference));
        }

        private static bool Matches(JToken value, int id) => TryGetReferenceId(value, out int candidate) && candidate == id;

        private static void Remove(JObject controller, string key, int id)
        {
            foreach (JToken reference in References(controller[key]).Where(entry => Matches(entry, id)).ToArray())
            {
                if (reference.Parent is JArray)
                    reference.Remove();
                else
                    controller[key] = JValue.CreateNull();
            }
        }

        private static PartData Metadata(ChildScript part) => (part.shape as Part)?.partData;
        private static bool Has(PartData part, string key) => part?.AdditionalData?.ContainsKey(key) == true;
        private static bool IsSequence(PartData part) => part?.Controller != null || Has(part, "survivalSequence");
        private static bool IsPiston(PartData part) => part?.Piston != null || Has(part, "survivalPiston");
        private static bool IsEngine(PartData part) => part?.GasEngine != null || part?.ElectricEngine != null ||
            part?.Scripted?.Classname is "GasEngine" or "ElectricEngine";
        private static bool IsDriverSeat(PartData part) => part?.Steering != null || part?.Scripted?.Classname == "DriverSeat";

        private static bool CanSendSignal(ChildScript source, PartData part)
        {
            if (References(source.Controller?["controllers"]).Any())
                return true;
            if (part == null)
                return source.Controller != null;
            return part.Logic != null || part.Lever != null || part.Button != null || part.Sensor != null || Has(part, "survivalSensor") ||
                part.Timer != null || IsSequence(part) || IsDriverSeat(part) || part.Seat != null ||
                (part.Scripted != null && !IsEngine(part)) || (source.shape?.mod != null && source.Controller != null);
        }

        private static bool CanReceiveSignal(ChildScript target, PartData part) =>
            target.Controller != null || IsSequence(part) || IsEngine(part) || IsPiston(part) ||
            part?.Logic != null || part?.Timer != null || part?.Thruster != null || Has(part, "survivalThruster") ||
            part?.Tone != null || part?.Horn != null || part?.Radio != null || part?.SimpleInteractive != null ||
            part?.Scripted != null || Has(part, "spotlight");
    }
}
