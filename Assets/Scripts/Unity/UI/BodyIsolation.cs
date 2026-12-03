using System.Collections.Generic;
using Assets.Scripts.Model.BlueprintObject;
using UnityEngine;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class BodyIsolation
    {
        private readonly List<Renderer> hidden = new();
        private readonly List<Collider> disabled = new();

        public BodyScript Body { get; private set; }

        public bool Allows(ChildScript part) => part != null && (Body == null || BodyScript.Of(part) == Body);

        public void Show(BlueprintScript blueprint, BodyScript body)
        {
            Clear();
            Body = body;
            foreach (BodyScript other in blueprint.Bodies)
                if (other != body)
                    Hide(other.gameObject);
            foreach (JointScript joint in blueprint.Joints)
                if (joint != null)
                    Hide(joint.gameObject);
        }

        private void Hide(GameObject group)
        {
            foreach (Renderer renderer in group.GetComponentsInChildren<Renderer>())
            {
                if (renderer.forceRenderingOff)
                    continue;
                renderer.forceRenderingOff = true;
                hidden.Add(renderer);
            }
            foreach (Collider collider in group.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled)
                    continue;
                collider.enabled = false;
                disabled.Add(collider);
            }
        }

        public void Clear()
        {
            foreach (Renderer renderer in hidden)
                if (renderer != null)
                    renderer.forceRenderingOff = false;
            foreach (Collider collider in disabled)
                if (collider != null)
                    collider.enabled = true;
            hidden.Clear();
            disabled.Clear();
            Body = null;
        }
    }
}
