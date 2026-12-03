using System;
using System.Collections.Generic;
using Assets.Scripts.Model.BlueprintObject;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class ConnectionMeshes : IDisposable
    {
        private const int VerticesPerBatch = 60000;
        private const int Sides = 10;
        private const int SphereBands = 5;
        private const float WireRadius = 0.043f;

        private static readonly Vector2[] Circle = CreateCircle(Sides);
        private static readonly Vector2[] Rim = CreateCircle(6);
        private static readonly Vector3[] Sphere = CreateSphere();

        private readonly struct BearingPlane
        {
            public readonly Vector3 Right;
            public readonly Vector3 Axis;
            public readonly Vector3 Up;

            public BearingPlane(Quaternion rotation)
            {
                Right = rotation * Vector3.right;
                Axis = rotation * Vector3.up;
                Up = rotation * Vector3.forward;
            }

            public Vector3 Radial(float angle) => Right * Mathf.Cos(angle) + Up * Mathf.Sin(angle);
        }

        private sealed class Batch
        {
            public readonly Mesh Mesh;
            public readonly MeshRenderer Renderer;

            public Batch(GameObject root, Material material)
            {
                var child = new GameObject("Connection Mesh", typeof(MeshFilter), typeof(MeshRenderer))
                {
                    layer = root.layer
                };
                child.transform.SetParent(root.transform, false);
                Mesh = new Mesh { name = "3D connections" };
                Mesh.MarkDynamic();
                child.GetComponent<MeshFilter>().sharedMesh = Mesh;
                Renderer = child.GetComponent<MeshRenderer>();
                Renderer.sharedMaterial = material;
                Renderer.shadowCastingMode = ShadowCastingMode.Off;
                Renderer.receiveShadows = false;
                Renderer.lightProbeUsage = LightProbeUsage.Off;
                Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        }

        private readonly GameObject root;
        private readonly Material material;
        private readonly List<Batch> batches = new List<Batch>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly List<int> triangles = new List<int>();
        private int usedBatches;

        public ConnectionMeshes()
        {
            root = new GameObject("3D Connection View") { layer = LayerMask.NameToLayer("Gizmo") };
            material = new Material(Resources.Load<Shader>("ConnectionGeometry")) { name = "3D connection colors" };
            root.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (root != null)
                root.SetActive(visible);
        }

        public void Begin()
        {
            usedBatches = 0;
            ClearBuffers();
        }

        public void Finish()
        {
            Flush();
            for (int index = usedBatches; index < batches.Count; index++)
                batches[index].Renderer.enabled = false;
        }

        public void AddWire(Vector3 from, Vector3 to, Quaternion sourceRotation, Color32 color, bool signal, bool reciprocal)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.003f)
            {
                // Feedback to the same position still needs a visible path.
                var plane = new BearingPlane(sourceRotation);
                Vector3 center = from + plane.Right * 0.23f;
                AddArc(center, plane, 0.23f, WireRadius, 0f, 360f, 20, color);
                AddArrow(center, plane, 0.23f, 45f, increasing: true, 0.16f, color);
                return;
            }

            Vector3 direction = delta / length;
            if (reciprocal)
            {
                Vector3 offset = Side(direction) * (WireRadius * 1.6f);
                from += offset;
                to += offset;
            }

            AddTube(from, to, WireRadius, WireRadius, color);
            if (signal && length > 0.5f)
            {
                Vector3 point = Vector3.Lerp(from, to, 0.72f);
                float arrowLength = Mathf.Min(0.22f, length * 0.25f);
                AddTube(point - direction * arrowLength, point, WireRadius * 2.05f, 0f, color);
            }
        }

        public void AddDot(Vector3 center, Color32 color, float radius)
        {
            Reserve(Sphere.Length);
            int first = vertices.Count;
            foreach (Vector3 normal in Sphere)
                AddVertex(center + radius * normal, normal, color);
            for (int row = 0; row < SphereBands; row++)
            for (int side = 0; side < Sides; side++)
            {
                int lower = first + row * Sides + side;
                int next = first + row * Sides + (side + 1) % Sides;
                AddTriangle(lower, lower + Sides, next);
                AddTriangle(next, lower + Sides, next + Sides);
            }
        }

        public void AddBearing(Vector3 center, Quaternion rotation, Color32 color, BearingDirection direction)
        {
            var plane = new BearingPlane(rotation);
            AddArc(center, plane, 0.26f, 0.06f, 0f, 360f, 24, color);
            AddArc(center, plane, 0.132f, 0.031f, 0f, 360f, 16, Color.Lerp(color, Color.white, 0.34f));
            Color32 arrow = Color.Lerp(color, Color.white, 0.22f);
            if ((direction & BearingDirection.Forward) != 0)
                AddRotation(center, plane, reverse: false, lower: false, arrow);
            if ((direction & BearingDirection.Reverse) != 0)
                AddRotation(center, plane, reverse: true, lower: direction == BearingDirection.Both, arrow);
        }

        private void AddRotation(Vector3 center, BearingPlane plane, bool reverse, bool lower, Color32 color)
        {
            const float bearingArrowRadius = 0.431f;
            float start = lower ? 198f : 18f;
            const float sweep = 144f;
            AddArc(center, plane, bearingArrowRadius, 0.03f, start, sweep, 16, color);
            // Seen from the positive bearing axis, a reversed bearing turns counterclockwise.
            AddArrow(center, plane, bearingArrowRadius, reverse ? start + sweep : start, reverse, 0.183f, color);
        }

        private void AddArrow(Vector3 center, BearingPlane plane, float radius, float angle, bool increasing,
            float length, Color32 color)
        {
            float radians = angle * Mathf.Deg2Rad;
            Vector3 point = center + plane.Radial(radians) * radius;
            Vector3 tangent = plane.Radial(radians + (increasing ? Mathf.PI / 2f : -Mathf.PI / 2f));
            AddTube(point - tangent * (length * 0.28f), point + tangent * (length * 0.72f), 0.078f, 0f, color);
        }

        private void AddArc(Vector3 center, BearingPlane plane, float radius, float thickness,
            float start, float sweep, int steps, Color32 color)
        {
            Reserve((steps + 1) * Rim.Length);
            int first = vertices.Count;
            for (int step = 0; step <= steps; step++)
            {
                Vector3 radial = plane.Radial((start + sweep * step / steps) * Mathf.Deg2Rad);
                Vector3 ring = center + radial * radius;
                foreach (Vector2 crossSection in Rim)
                {
                    Vector3 normal = radial * crossSection.x + plane.Axis * crossSection.y;
                    AddVertex(ring + normal * thickness, normal, color);
                }
            }

            for (int step = 0; step < steps; step++)
            for (int side = 0; side < Rim.Length; side++)
            {
                int vertex = first + step * Rim.Length + side;
                int next = first + step * Rim.Length + (side + 1) % Rim.Length;
                AddTriangle(vertex, next, vertex + Rim.Length);
                AddTriangle(next, next + Rim.Length, vertex + Rim.Length);
            }
        }

        private void AddTube(Vector3 start, Vector3 end, float startRadius, float endRadius, Color32 color)
        {
            Reserve(Sides * 2 + 2);
            Vector3 axis = end - start;
            float length = axis.magnitude;
            axis /= length;
            Vector3 right = Side(axis);
            Vector3 up = Vector3.Cross(axis, right);
            int first = vertices.Count;
            foreach (Vector2 point in Circle)
            {
                Vector3 radial = right * point.x + up * point.y;
                Vector3 normal = (radial + axis * ((startRadius - endRadius) / length)).normalized;
                AddVertex(start + radial * startRadius, normal, color);
                AddVertex(end + radial * endRadius, normal, color);
            }
            int startCap = vertices.Count;
            AddVertex(start, -axis, color);
            int endCap = vertices.Count;
            AddVertex(end, axis, color);

            for (int side = 0; side < Sides; side++)
            {
                int a = first + 2 * side;
                int b = first + 2 * ((side + 1) % Sides);
                AddTriangle(a, b, a + 1);
                AddTriangle(startCap, b, a);
                if (endRadius > 0f)
                {
                    AddTriangle(b, b + 1, a + 1);
                    AddTriangle(endCap, a + 1, b + 1);
                }
            }
        }

        private static Vector3 Side(Vector3 direction)
        {
            Vector3 reference = Mathf.Abs(direction.y) < 0.92f ? Vector3.up : Vector3.forward;
            return Vector3.Cross(direction, reference).normalized;
        }

        private void AddVertex(Vector3 position, Vector3 normal, Color32 color)
        {
            vertices.Add(position);
            normals.Add(normal);
            colors.Add(color);
        }

        private void AddTriangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private void Reserve(int vertexCount)
        {
            if (vertices.Count + vertexCount > VerticesPerBatch)
                Flush();
        }

        private void Flush()
        {
            if (vertices.Count == 0)
                return;
            if (usedBatches == batches.Count)
                batches.Add(new Batch(root, material));

            Batch batch = batches[usedBatches++];
            batch.Mesh.Clear();
            batch.Mesh.SetVertices(vertices);
            batch.Mesh.SetNormals(normals);
            batch.Mesh.SetColors(colors);
            batch.Mesh.SetTriangles(triangles, 0);
            batch.Renderer.enabled = true;
            ClearBuffers();
        }

        private void ClearBuffers()
        {
            vertices.Clear();
            normals.Clear();
            colors.Clear();
            triangles.Clear();
        }

        private static Vector2[] CreateCircle(int sides)
        {
            var result = new Vector2[sides];
            for (int index = 0; index < sides; index++)
            {
                float angle = index * 2f * Mathf.PI / sides;
                result[index] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return result;
        }

        private static Vector3[] CreateSphere()
        {
            var result = new Vector3[(SphereBands + 1) * Sides];
            for (int row = 0; row <= SphereBands; row++)
            {
                float angle = Mathf.PI * (row / (float)SphereBands - 0.5f);
                float radius = Mathf.Cos(angle);
                float height = Mathf.Sin(angle);
                for (int side = 0; side < Sides; side++)
                    result[row * Sides + side] = new Vector3(radius * Circle[side].x, height, radius * Circle[side].y);
            }
            return result;
        }

        public void Dispose()
        {
            foreach (Batch batch in batches)
                Object.Destroy(batch.Mesh);
            Object.Destroy(material);
            Object.Destroy(root);
        }
    }
}
