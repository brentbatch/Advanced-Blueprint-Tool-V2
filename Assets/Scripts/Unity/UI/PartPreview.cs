using System;
using System.Linq;
using Assets.Scripts.Model.BlueprintObject;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class PartPreview : IDisposable
    {
        private static readonly Vector3 ViewOffset = new Vector3(1.8f, 1.35f, -2.4f).normalized;
        private readonly GameObject stage;
        private readonly Camera camera;
        private readonly RenderTexture target;
        private readonly RawImage image;
        private readonly int layer;
        private GameObject model;

        public PartPreview(Transform owner, RawImage image, int width = 384, int height = 272)
        {
            this.image = image;
            layer = LayerMask.NameToLayer("PartPreview");
            if (layer < 0)
                throw new InvalidOperationException("The PartPreview layer is missing.");

            stage = new GameObject("Part Preview Stage");
            stage.transform.SetParent(owner, false);
            stage.transform.position = new Vector3(0f, -10000f, 0f);

            GameObject cameraObject = new GameObject("Part Preview Camera", typeof(Camera));
            cameraObject.transform.SetParent(stage.transform, false);
            camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(12, 24, 29, 255);
            camera.cullingMask = 1 << layer;
            camera.nearClipPlane = 0.025f;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;

            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "Part Preview",
                antiAliasing = 2
            };
            camera.targetTexture = target;
            image.texture = target;
            stage.SetActive(false);
        }

        public void Show(ChildScript part)
        {
            Clear();
            MeshRenderer[] renderers = part.GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => renderer.enabled && renderer.GetComponent<MeshFilter>()?.sharedMesh != null)
                .ToArray();
            if (renderers.Length == 0)
                return;

            Bounds bounds = renderers[0].bounds;
            foreach (MeshRenderer renderer in renderers)
                bounds.Encapsulate(renderer.bounds);

            model = new GameObject("Selected Part");
            model.transform.SetParent(stage.transform, false);
            foreach (MeshRenderer renderer in renderers)
            {
                Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var surface = new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer));
                surface.layer = layer;
                surface.transform.SetParent(model.transform, false);
                surface.transform.localPosition = renderer.transform.position - bounds.center;
                surface.transform.localRotation = renderer.transform.rotation;
                surface.transform.localScale = renderer.transform.lossyScale;
                surface.GetComponent<MeshFilter>().sharedMesh = mesh;
                var previewRenderer = surface.GetComponent<MeshRenderer>();
                previewRenderer.sharedMaterials = renderer.sharedMaterials;
                previewRenderer.shadowCastingMode = ShadowCastingMode.Off;
                previewRenderer.receiveShadows = false;
            }

            float radius = Mathf.Max(0.1f, bounds.extents.magnitude);
            camera.orthographicSize = radius * 1.12f;
            camera.farClipPlane = radius * 9f;
            camera.transform.localPosition = ViewOffset * radius * 3f;
            camera.transform.localRotation = Quaternion.LookRotation(-ViewOffset, Vector3.up);
            image.enabled = true;
            Render();
        }

        public void Render()
        {
            if (model == null)
                return;

            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            stage.SetActive(true);
            try
            {
                if (RenderPipeline.SupportsRenderRequest(camera, request))
                    RenderPipeline.SubmitRenderRequest(camera, request);
            }
            finally
            {
                stage.SetActive(false);
            }
        }

        public void Clear()
        {
            if (model != null)
            {
                model.SetActive(false);
                Object.Destroy(model);
                model = null;
            }
            if (image != null)
                image.enabled = false;
        }

        public void Dispose()
        {
            Clear();
            if (image != null)
                image.texture = null;
            Object.Destroy(stage);
            target.Release();
            Object.Destroy(target);
        }
    }
}
