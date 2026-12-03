using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Localization;
using Assets.Scripts.Operations;
using Newtonsoft.Json.Linq;
using Body = Assets.Scripts.Model.Data.Body;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Model.BlueprintObject
{
    internal sealed class BlueprintWeld : Operation
    {
        private readonly BlueprintScript blueprint;
        private readonly BodyScript first;
        private readonly BodyScript second;
        private readonly int secondIndex;
        private readonly ChildScript[] moved;
        private readonly int originalFirstCount;
        private readonly Body originalBody;
        private readonly Body mergedBody;
        private readonly List<JointScript> originalJoints;
        private readonly List<JointScript> remainingJoints;
        private readonly HashSet<JointScript> removedJoints;
        private readonly List<(ChildScript Part, List<JointScript> Before, List<JointScript> After)> jointLinks = new();
        private readonly List<(ChildScript Part, JObject Before, JObject After)> controllers = new();

        public int FirstCount => originalFirstCount;
        public int SecondCount => moved.Length;
        public int RemovedJointCount => removedJoints.Count;
        public int RemovedWireCount { get; private set; }

        public static BlueprintWeld Prepare(BlueprintScript blueprint, ChildScript from, ChildScript to, out UiText error)
        {
            BodyScript first = BodyScript.Of(from);
            BodyScript second = BodyScript.Of(to);
            if (blueprint == null || first == null || second == null ||
                !blueprint.Bodies.Contains(first) || !blueprint.Bodies.Contains(second))
            {
                error = "请选择当前蓝图中的两个零件。";
                return null;
            }
            if (first == second)
            {
                error = "这两个零件已经在同一个焊接整体中。";
                return null;
            }

            Body merged = first.SourceBody;
            if (second.SourceBody?.AdditionalData is { Count: > 0 } secondData)
            {
                var data = first.SourceBody?.AdditionalData == null
                    ? new Dictionary<string, JToken>()
                    : new Dictionary<string, JToken>(first.SourceBody.AdditionalData);
                foreach (var field in secondData)
                {
                    if (data.TryGetValue(field.Key, out JToken existing) && !JToken.DeepEquals(existing, field.Value))
                    {
                        error = Format($"两个整体保存的「{field.Key}」不同，合并会丢失其中一份数据。");
                        return null;
                    }
                    data[field.Key] = field.Value;
                }
                merged = new Body { AdditionalData = data };
            }

            error = default;
            return new BlueprintWeld(blueprint, first, second, merged);
        }

        private BlueprintWeld(BlueprintScript blueprint, BodyScript first, BodyScript second, Body merged)
        {
            this.blueprint = blueprint;
            this.first = first;
            this.second = second;
            originalBody = first.SourceBody;
            mergedBody = merged;
            secondIndex = blueprint.Bodies.IndexOf(second);
            moved = second.Childs.ToArray();
            originalFirstCount = first.Childs.Count;
            originalJoints = new List<JointScript>(blueprint.Joints);
            removedJoints = new HashSet<JointScript>(originalJoints.Where(joint =>
            {
                BodyScript a = BodyScript.Of(joint.childA);
                BodyScript b = BodyScript.Of(joint.childB);
                return (a == first && b == second) || (a == second && b == first);
            }));
            remainingJoints = originalJoints.Where(joint => !removedJoints.Contains(joint)).ToList();
            if (removedJoints.Count == 0)
                return;

            var jointIds = new HashSet<int>(removedJoints.Select(joint => joint.Id));
            jointIds.ExceptWith(remainingJoints.Select(joint => joint.Id));
            var signalIds = new HashSet<int>();
            foreach (JointScript joint in removedJoints)
                if (BlueprintConnections.TryGetId(joint.Controller?["id"], out int id))
                    signalIds.Add(id);

            ChildScript[] retainedParts = BlueprintConnections.Parts(blueprint).Where(part =>
                part is not JointScript joint || !removedJoints.Contains(joint)).ToArray();
            foreach (ChildScript part in retainedParts)
                if (BlueprintConnections.TryGetId(part.Controller?["id"], out int id))
                    signalIds.Remove(id);

            foreach (ChildScript part in retainedParts)
            {
                if (part.connectedJoints?.Any(removedJoints.Contains) == true)
                    jointLinks.Add((part, part.connectedJoints,
                        part.connectedJoints.Where(joint => !removedJoints.Contains(joint)).ToList()));

                JObject controller = part.Controller;
                JObject updated = null;
                RemoveReferences(controller, ref updated, "controllers", signalIds);
                RemoveReferences(controller, ref updated, "joints", jointIds);
                RemoveReferences(controller, ref updated, "steering", jointIds);
                if (updated != null)
                    controllers.Add((part, controller, updated));
            }
        }

        private void RemoveReferences(JObject original, ref JObject updated, string field, HashSet<int> ids)
        {
            bool Removed(JToken entry) => BlueprintConnections.TryGetReferenceId(entry, out int id) && ids.Contains(id);
            if (ids.Count == 0 || !BlueprintConnections.References(original?[field]).Any(Removed))
                return;

            updated ??= (JObject)original.DeepClone();
            foreach (JToken entry in BlueprintConnections.References(updated[field]).Where(Removed).ToArray())
            {
                if (entry.Parent is JArray)
                    entry.Remove();
                else
                    updated[field] = JValue.CreateNull();
                RemovedWireCount++;
            }
        }

        public override void Execute() => SetMerged(true);

        public override void Undo() => SetMerged(false);

        private void SetMerged(bool merged)
        {
            if (merged)
            {
                first.Childs.AddRange(moved);
                second.Childs.Clear();
                blueprint.Bodies.RemoveAt(secondIndex);
            }
            else
            {
                first.Childs.RemoveRange(originalFirstCount, moved.Length);
                second.Childs.AddRange(moved);
                blueprint.Bodies.Insert(secondIndex, second);
            }
            first.SourceBody = merged ? mergedBody : originalBody;
            BodyScript target = merged ? first : second;
            foreach (ChildScript part in moved)
            {
                part.transform.SetParent(target.transform, worldPositionStays: true);
                part.Body = target;
            }

            blueprint.Joints.Clear();
            blueprint.Joints.AddRange(merged ? remainingJoints : originalJoints);
            foreach (var link in jointLinks)
                link.Part.connectedJoints = merged ? link.After : link.Before;
            foreach (var edit in controllers)
                edit.Part.Controller = (JObject)(merged ? edit.After : edit.Before).DeepClone();
            foreach (JointScript joint in removedJoints)
                joint.gameObject.SetActive(!merged);
            blueprint.UpdateTopology();
        }
    }
}
