using Assets.Scripts.Model.Game;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Assets.Scripts.Model.BlueprintObject
{
    public class JointScript : ChildScript
    {
        public int Id { get; set; }
        public ChildScript childA { get; set; }
        public ChildScript childB { get; set; }
        internal Data.Joint SourceJoint { get; set; }


        [ContextMenu("rotation")]
        void SetRotationDebug()
        {
            this.SetBlueprintRotation(this.xaxis, this.zaxis);
        }

        public override (int, int, int) GetBlueprintPosition() //fkd in joints
        {
            (int xaxis, int zaxis) = this.GetBlueprintRotation();
            Vector3Int offset = GetRotationPositionOffset(xaxis, zaxis);
            // re-hack position offset:
            var position = transform.position - offset;
            return (Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z), Mathf.RoundToInt(position.y));
        }

        public void DoRotationPositionOffset(int xaxis, int zaxis) 
        {
            // un-hack position when loading from blueprint JSON to unity script.
            Vector3Int offset = GetRotationPositionOffset(xaxis, zaxis);
            gameObject.transform.position += offset;
        }

        private Vector3Int GetRotationPositionOffset(int xaxis, int zaxis) // unity xyz
        {
            Vector3Int offset = Vector3Int.zero;
            var xAbs = Math.Abs(xaxis);
            //var zAbs = Math.Abs(zaxis);

            if (xaxis == -1 || (zaxis == -1 && xAbs != 1) || ((xaxis == 2 && zaxis == 3) || (xaxis == 3 && zaxis == -2) || (xaxis == -2 && zaxis == -3) || (xaxis == -3 && zaxis == 2)))
            {
                offset.x = 1;
            }
            if (xaxis == -3 || (zaxis == -3 && xAbs != 3) || ((xaxis == 1 && zaxis == 2) || (xaxis == 2 && zaxis == -1) || (xaxis == -1 && zaxis == -2) || (xaxis == -2 && zaxis == 1)))
            {
                offset.y = 1;
            }
            if (xaxis == -2 || (zaxis == -2 && xAbs != 2) || (xaxis == 3 && zaxis == 1) || ((xaxis == 1 && zaxis == -3) || (xaxis == -3 && zaxis == -1) || (xaxis == -1 && zaxis == 3)))
            {
                offset.z = 1;
            }
            return offset;
        }

        internal Data.Joint ToBlueprintData(IReadOnlyDictionary<ChildScript, int> indices) // z is up
        {
            Data.PartData partData = (shape as Part)?.partData;

            (int x, int y, int z) = this.GetBlueprintPosition();

            (int xaxis, int zaxis) = this.GetBlueprintRotation();

            Data.Pos posA = new Data.Pos { X = x, Y = y, Z = z, AdditionalData = SourceJoint?.PosA?.AdditionalData };
            bool originalRotation = SourceJoint != null && xaxis == SourceJoint.XaxisA && zaxis == SourceJoint.ZaxisA;
            Data.Pos posB = null;
            if (originalRotation)
            {
                if (SourceJoint.PosB != null && (childB != null || SourceJoint.ChildB == -1))
                {
                    // The two sides of a saved joint can have different orientations and anchors.
                    posB = new Data.Pos
                    {
                        X = SourceJoint.PosB.X + x - SourceJoint.PosA.X,
                        Y = SourceJoint.PosB.Y + y - SourceJoint.PosA.Y,
                        Z = SourceJoint.PosB.Z + z - SourceJoint.PosA.Z,
                        AdditionalData = SourceJoint.PosB.AdditionalData
                    };
                }
            }
            else if (childB != null)
            {
                int axis = Math.Abs(zaxis);
                int offset = partData?.Bearing != null ? 0 : Mathf.RoundToInt(GetComponent<BoxCollider>().size.y) * Math.Sign(zaxis);
                posB = new Data.Pos
                {
                    X = x + (axis == 1 ? offset : 0),
                    Y = y + (axis == 2 ? offset : 0),
                    Z = z + (axis == 3 ? offset : 0),
                    AdditionalData = SourceJoint?.PosB?.AdditionalData
                };
            }
            Data.Joint joint = new Data.Joint()
            {
                ChildA = childA != null && indices.TryGetValue(childA, out int a) ? a : -1,
                ChildB = childB != null && indices.TryGetValue(childB, out int b) ? b : -1,
                Color = this.GetColorStr(),
                Controller = this.Controller,
                Id = this.Id,
                ShapeId = partData?.Uuid ?? SourceJoint?.ShapeId,
                PosA = posA,
                PosB = posB,
                XaxisA = xaxis,
                XaxisB = originalRotation ? SourceJoint.XaxisB : xaxis,
                ZaxisA = zaxis,
                ZaxisB = originalRotation ? SourceJoint.ZaxisB : zaxis,
                AdditionalData = SourceJoint?.AdditionalData
            };

            return joint;
        }

        public override void Destroy()
        {
            UnityEngine.GameObject.Destroy(gameObject);
            // nothing else for now
        }
    }
}
