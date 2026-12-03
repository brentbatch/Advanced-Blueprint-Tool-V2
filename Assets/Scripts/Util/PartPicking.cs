using System.Collections.Generic;
using Assets.Scripts.Model.BlueprintObject;
using UnityEngine;

namespace Assets.Scripts.Util
{
    internal static class PartPicking
    {
        public static List<ChildScript> InFrontCell(Ray ray, BlueprintScript blueprint)
        {
            var candidates = new List<ChildScript>();
            if (blueprint == null)
                return candidates;

            Physics.SyncTransforms();
            int mask = ~(1 << LayerMask.NameToLayer("Gizmo"));
            RaycastHit nearest = default;
            ChildScript first = null;
            float bestDistance = float.PositiveInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(ray, 500f, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= bestDistance)
                    continue;
                ChildScript part = FindPart(hit.collider, blueprint);
                if (part == null)
                    continue;
                nearest = hit;
                first = part;
                bestDistance = hit.distance;
            }
            if (first == null)
                return candidates;

            // Sample just inside the clicked surface so a face on a grid boundary selects the occupied cell.
            Vector3Int cell = Vector3Int.FloorToInt(nearest.point + ray.direction * 0.002f);
            Vector3 center = (Vector3)cell + Vector3.one * 0.5f;
            var distinct = new HashSet<ChildScript> { first };
            candidates.Add(first);
            foreach (Collider collider in Physics.OverlapBox(center, Vector3.one * 0.4995f,
                         Quaternion.identity, mask, QueryTriggerInteraction.Ignore))
            {
                ChildScript part = FindPart(collider, blueprint);
                if (part != null && distinct.Add(part))
                    candidates.Add(part);
            }
            return candidates;
        }

        private static ChildScript FindPart(Collider collider, BlueprintScript blueprint)
        {
            ChildScript part = collider.GetComponentInParent<ChildScript>();
            return part != null && part.transform.IsChildOf(blueprint.transform) ? part : null;
        }
    }
}
