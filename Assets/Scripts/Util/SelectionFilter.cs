using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Unity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Util
{
    [Serializable]
    public struct SelectionFilter // struct because i want a copy when i pass it to the OperationInvoker (for undo purposes)
    {
        private int layerMask;
        private List<GameObject> selectedObjects;
        private GameObject selectedObject;
        private Bounds selectedObjectBounds;

        public Vector3Int min;
        public Vector3Int max;
        public bool IsMultiSelection { get; private set; }
        public GameObject SingleSelectedObject => IsMultiSelection ? null : selectedObject;


        public static SelectionFilter NewSelection(RaycastHit raycastHit, int layerMask = ~(1 << 8))
        {
            var selection = new SelectionFilter 
            {
                layerMask = layerMask
            };
            selection.DoSelection(raycastHit);
            return selection;
        }
        public void DoSelection(RaycastHit raycastHit)
        {
            if (raycastHit.Equals(default(RaycastHit)))
                return;
            GameObject clicked = GetSelectedObject(raycastHit.collider);
            if (selectedObject == null)
            {
                // new 
                selectedObject = clicked;
                selectedObjectBounds = raycastHit.collider.bounds;
                min = Vector3Int.RoundToInt(selectedObjectBounds.min);
                max = Vector3Int.RoundToInt(selectedObjectBounds.max);
            }
            else if (clicked != selectedObject)
            {
                // extend
                IsMultiSelection = true;
                var min1 = selectedObjectBounds.min;
                var max1 = selectedObjectBounds.max;
                var otherMin = raycastHit.collider.bounds.min;
                var otherMax = raycastHit.collider.bounds.max;
                Vector3Int newMin = default, newMax = default;
                newMin.x = Mathf.RoundToInt(Mathf.Min(min1.x, max1.x, otherMin.x, otherMax.x));
                newMin.y = Mathf.RoundToInt(Mathf.Min(min1.y, max1.y, otherMin.y, otherMax.y));
                newMin.z = Mathf.RoundToInt(Mathf.Min(min1.z, max1.z, otherMin.z, otherMax.z));
                newMax.x = Mathf.RoundToInt(Mathf.Max(min1.x, max1.x, otherMin.x, otherMax.x));
                newMax.y = Mathf.RoundToInt(Mathf.Max(min1.y, max1.y, otherMin.y, otherMax.y));
                newMax.z = Mathf.RoundToInt(Mathf.Max(min1.z, max1.z, otherMin.z, otherMax.z));
                if (newMin.Equals(min))
                    max = newMax;
                else
                    min = newMin;
            }
        }



        public static SelectionFilter FromSelection(Vector3Int min, Vector3Int max, int layerMask = ~(1 << 8))
        {
            var selection = new SelectionFilter
            {
                min = min,
                max = max,
                IsMultiSelection = true,
                layerMask = layerMask
            };
            return selection;
        }
        public static SelectionFilter FromGameObjects(List<GameObject> gameObjects, Vector3Int min, Vector3Int max) =>
            new SelectionFilter
            {
                min = min,
                max = max,
                selectedObjects = gameObjects,
                IsMultiSelection = true
            };
        public static SelectionFilter FromGameObject(GameObject gameObject)
        {
            Bounds selectedObjectBounds = GetPickingBounds(gameObject);
            var selection = new SelectionFilter
            {
                layerMask = ~(1 << LayerMask.NameToLayer("Gizmo")),
                min = Vector3Int.RoundToInt(selectedObjectBounds.min),
                max = Vector3Int.RoundToInt(selectedObjectBounds.max),
                selectedObject = gameObject,
                selectedObjectBounds = selectedObjectBounds,
            };
            return selection;
        }

        internal SelectionFilter RefreshBounds()
        {
            if (!IsMultiSelection)
                return selectedObject == null ? default : FromGameObject(selectedObject);

            return FromGameObjects(GetSelectedGameObjects().Where(item => item != null).ToList());
        }

        internal static SelectionFilter FromGameObjects(List<GameObject> objects)
        {
            if (objects.Count == 0)
                return default;
            Bounds bounds = GetPickingBounds(objects[0]);
            for (int index = 1; index < objects.Count; index++)
                bounds.Encapsulate(GetPickingBounds(objects[index]));
            return FromGameObjects(objects, Vector3Int.RoundToInt(bounds.min), Vector3Int.RoundToInt(bounds.max));
        }

        internal static Bounds GetPickingBounds(GameObject gameObject)
        {
            var box = gameObject.GetComponent<BoxCollider>();
            if ((box == null || !box.enabled) && gameObject.GetComponentInChildren<MeshCollider>() is MeshCollider mesh)
                return mesh.bounds;
            return box != null ? box.bounds : new Bounds(gameObject.transform.position, Vector3.zero);
        }


        public Vector3 GetCenter()
        {
            if (!IsMultiSelection && selectedObjectBounds != null)
                return selectedObjectBounds.center;
            return ((Vector3)(max + min)) / 2;
        }

        public Vector3Int GetSize()
        {
            if (!IsMultiSelection && selectedObjectBounds != null)
                return Vector3Int.RoundToInt(selectedObjectBounds.size);
            return (max - min);
        }


        public List<GameObject> GetSelectedGameObjects()
        {
            if (this.IsMultiSelection && selectedObjects?.Count() == default) // null or 0
                CalculateSelectedGameObjectsFromSelection();
            return this.selectedObjects ?? new List<GameObject> { selectedObject };
        }

        private void CalculateSelectedGameObjectsFromSelection()
        {
            selectedObjects = Physics.OverlapBox(GetCenter(), (Vector3)GetSize() * 0.4999f, Quaternion.identity, layerMask)
                .Select(GetSelectedObject)
                .Distinct()
                .ToList();
        }

        private static GameObject GetSelectedObject(Collider collider)
        {
            var child = collider.GetComponentInParent<ChildScript>();
            return child != null ? child.gameObject : collider.gameObject;
        }

    }
}
