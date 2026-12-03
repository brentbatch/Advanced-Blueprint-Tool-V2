using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Loaders;
using Assets.Scripts.Localization;
using Assets.Scripts.Model.Data;
using Newtonsoft.Json.Linq;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Model.BlueprintObject
{
    internal readonly struct BlueprintIssue
    {
        public UiText Kind { get; }
        public UiText Detail { get; }
        public int Index { get; }
        public bool IsJoint { get; }

        public BlueprintIssue(UiText kind, UiText detail, int index = -1, bool isJoint = false)
        {
            Kind = kind;
            Detail = detail;
            Index = index;
            IsJoint = isJoint;
        }
    }

    internal static class BlueprintCheck
    {
        public static List<BlueprintIssue> Run(BlueprintData data, BlueprintScript live = null)
        {
            var issues = new List<BlueprintIssue>();
            if (data?.Bodies == null || data.Bodies.Count == 0)
            {
                issues.Add(new BlueprintIssue("结构", "蓝图没有焊接整体。"));
                return issues;
            }

            var children = new List<(Child Child, int Body)>();
            for (int bodyIndex = 0; bodyIndex < data.Bodies.Count; bodyIndex++)
            {
                List<Child> parts = data.Bodies[bodyIndex]?.Childs;
                if (parts == null || parts.Count == 0)
                {
                    issues.Add(new BlueprintIssue("结构", Format($"整体 {bodyIndex + 1} 没有零件。")));
                    continue;
                }
                children.AddRange(parts.Select(part => (part, bodyIndex)));
            }

            var joints = data.Joints ?? new List<Joint>();
            var controllerIds = new Dictionary<int, int>();
            var jointIds = new Dictionary<int, int>();
            foreach (JObject controller in children.Select(part => part.Child?.Controller).Concat(joints.Select(joint => joint?.Controller)))
                if (BlueprintConnections.TryGetId(controller?["id"], out int id))
                    CountId(controllerIds, id);
            foreach (Joint joint in joints)
                if (joint != null)
                    CountId(jointIds, joint.Id);

            void CheckShape(string uuid, UiText label, int index, bool isJoint)
            {
                if (!PartLoader.IsKnownShape(uuid))
                    issues.Add(new BlueprintIssue("缺失零件", Format($"{label}的零件定义未找到 · {(UiText)(uuid ?? "无 UUID")}"), index, isJoint));
            }

            void CheckController(JObject controller, UiText label, int index, bool isJoint)
            {
                if (controller == null)
                    return;

                JToken idToken = controller["id"];
                if (BlueprintConnections.TryGetId(idToken, out int id) && controllerIds[id] > 1)
                    issues.Add(new BlueprintIssue("重复连线 ID", Format($"{label}使用的 ID {id} 与其他零件重复。"), index, isJoint));
                else if (idToken != null && idToken.Type != JTokenType.Null && !BlueprintConnections.TryGetId(idToken, out _))
                    issues.Add(new BlueprintIssue("无效连线 ID", Format($"{label}的连线 ID 无法读取。"), index, isJoint));

                CheckReferences("controllers", "信号输出", controllerIds);
                CheckReferences("joints", "关节控制", jointIds);
                CheckReferences("steering", "转向控制", jointIds);

                void CheckReferences(string field, UiText connection, Dictionary<int, int> targets)
                {
                    foreach (JToken entry in BlueprintConnections.References(controller[field]))
                    {
                        if (entry.Type == JTokenType.Null)
                            continue;
                        if (!BlueprintConnections.TryGetReferenceId(entry, out int target))
                            issues.Add(new BlueprintIssue("失效连线", Format($"{label}的{connection}缺少有效的目标 ID。"), index, isJoint));
                        else if (!targets.TryGetValue(target, out int count))
                            issues.Add(new BlueprintIssue("失效连线", Format($"{label}的{connection}找不到目标 ID {target}。"), index, isJoint));
                        else if (count > 1)
                            issues.Add(new BlueprintIssue("失效连线", Format($"{label}的{connection}指向多个 ID 为 {target} 的目标。"), index, isJoint));
                    }
                }
            }

            for (int i = 0; i < children.Count; i++)
            {
                Child child = children[i].Child;
                UiText label = Format($"零件 {i + 1}");
                if (child == null)
                {
                    issues.Add(new BlueprintIssue("结构", Format($"{label}的数据为空。"), i));
                    continue;
                }
                CheckShape(child.ShapeId, label, i, false);
                CheckController(child.Controller, label, i, false);
                foreach (JointReference reference in child.Joints ?? Enumerable.Empty<JointReference>())
                    if (reference == null || !jointIds.ContainsKey(reference.Id))
                        issues.Add(new BlueprintIssue("失效关节引用", Format($"{label}找不到关节 {reference?.Id.ToString() ?? "ID"}。"), i));
            }

            bool ValidChild(int index) => index >= 0 && index < children.Count && children[index].Child != null;
            for (int i = 0; i < joints.Count; i++)
            {
                Joint joint = joints[i];
                if (joint == null)
                {
                    issues.Add(new BlueprintIssue("结构", Format($"第 {i + 1} 个关节的数据为空。"), i, true));
                    continue;
                }
                UiText label = Format($"关节 {joint.Id}");
                CheckShape(joint.ShapeId, label, i, true);
                CheckController(joint.Controller, label, i, true);
                if (jointIds[joint.Id] > 1)
                    issues.Add(new BlueprintIssue("重复关节 ID", Format($"{label}的 ID 重复。"), i, true));
                bool validA = ValidChild(joint.ChildA);
                bool validB = ValidChild(joint.ChildB);
                bool missingOriginalB = live != null && i < live.Joints.Count &&
                    live.Joints[i].SourceJoint is Joint source && source.ChildB != -1 && live.Joints[i].childB == null;
                if (!validA)
                    issues.Add(new BlueprintIssue("关节端点", Format($"{label}的 A 端找不到零件。"), i, true));
                if (!validB && (joint.ChildB != -1 || missingOriginalB))
                    issues.Add(new BlueprintIssue("关节端点", Format($"{label}的 B 端找不到零件。"), i, true));
                if (validA && validB && children[joint.ChildA].Body == children[joint.ChildB].Body)
                    issues.Add(new BlueprintIssue("关节端点", Format($"{label}的两端属于同一个焊接整体。"), i, true));
            }

            return issues;
        }

        private static void CountId(Dictionary<int, int> ids, int id)
        {
            ids.TryGetValue(id, out int count);
            ids[id] = count + 1;
        }
    }
}
