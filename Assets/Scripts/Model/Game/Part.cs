using Assets.Scripts.Context;
using Assets.Scripts.Loaders;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Unity;
using Assimp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Assets.Scripts.Resolver;
using UnityEngine;

namespace Assets.Scripts.Model.Game
{
    public class Part : Shape
    {
        private static AssimpContext assimpImporter = new AssimpContext();

        public PartData partData;

        public UnityEngine.Mesh[] pose0;
        public UnityEngine.Mesh[] pose1;
        public UnityEngine.Mesh[] pose2;
        public string[] materials;

        public Vector3 bounds;

        public Part(PartData partData, ModContext mod = null) : base(mod)
        {
            this.partData = partData;
            this.partData.LoadRenderableData(mod?.ModFolderPath); // load json file

            //importer.SetConfig(new Assimp.Configs.MeshVertexLimitConfig(60000));
            //importer.SetConfig(new Assimp.Configs.MeshTriangleLimitConfig(60000));
            //importer.SetConfig(new Assimp.Configs.RemoveDegeneratePrimitivesConfig(true));
            //importer.SetConfig(new Assimp.Configs.SortByPrimitiveTypeConfig(Assimp.PrimitiveType.Line | Assimp.PrimitiveType.Point));
            //Assimp.PostProcessSteps postProcessSteps = Assimp.PostProcessPreset.TargetRealTimeMaximumQuality | Assimp.PostProcessSteps.MakeLeftHanded | Assimp.PostProcessSteps.FlipWindingOrder;
        }

        public override GameObject Instantiate(Transform parent)
        {
            var gameObject = UnityEngine.Object.Instantiate(GameController.Instance.Part, parent);

            if (this.subMeshes == null)
                LoadMesh();

            if (this.bounds == default)
                this.CalculateBounds();

            var collider = gameObject.GetComponent<BoxCollider>();
            collider.size = this.bounds == default ? Vector3.one : this.bounds;
            collider.center = collider.size / 2f;

            if (subMeshes == null || subMeshes.Length == 0)
            {
                GameObject fallback = UnityEngine.Object.Instantiate(GameController.Instance.Cube, gameObject.transform);
                Vector3 fallbackBounds = this.bounds == default ? Vector3.one : this.bounds;
                fallback.transform.localPosition = fallbackBounds / 2f;
                fallback.transform.localScale = fallbackBounds;
                return gameObject;
            }

            for (int i = 0; i < subMeshes.Length; i++)
            {
                var subMesh = subMeshes[i];
                GameObject subMeshGameObject = UnityEngine.Object.Instantiate(GameController.Instance.SubMesh, gameObject.transform);
                subMeshGameObject.GetComponent<MeshFilter>().mesh = subMesh;

                subMeshGameObject.transform.position = this.bounds / 2;

                if ( materials[i % materials.Length].ToLower().Contains("glass"))
                {
                    subMeshGameObject.GetComponent<MeshRenderer>().material = new UnityEngine.Material(GameController.Instance.glassPartMaterial);
                    subMeshGameObject.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    subMeshGameObject.GetComponent<Renderer>().receiveShadows = false;
                }
            }
            return gameObject;
        }

        private void CalculateBounds()
        {
            if (partData.Box != null)
                this.bounds = new Vector3(partData.Box.X, partData.Box.Z, partData.Box.Y);
            if (partData.Sphere != null)
                this.bounds = new Vector3(partData.Sphere.Diameter, partData.Sphere.Diameter, partData.Sphere.Diameter);
            if (partData.Hull != null)
            {
                this.bounds = new Vector3(partData.Hull.X, partData.Hull.Z, partData.Hull.Y);
            }
            if (partData.Cylinder != null)
            {
                var cylinder = partData.Cylinder;
                switch (cylinder.Axis.ToLower())
                {
                    case "x":
                        this.bounds = new Vector3(cylinder.Depth, cylinder.Diameter, cylinder.Diameter);
                        break;
                    case "y":
                        this.bounds = new Vector3(cylinder.Diameter, cylinder.Diameter, cylinder.Depth);
                        break;
                    case "z":
                        this.bounds = new Vector3(cylinder.Diameter, cylinder.Depth, cylinder.Diameter);
                        break;
                }
            }
        }

        public override void ApplyTextures(GameObject gameObject)
        {
            if (TextureInfoList == null)
                LoadTextures();

            if (TextureInfoList == null || TextureInfoList.Count == 0 || TextureLoader.Instance == null)
                return;

            MeshRenderer[] meshRenderers = gameObject.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < subMeshes.Length && i < meshRenderers.Length; i++)
            {
                var material = meshRenderers[i].material;
                int index = i % TextureInfoList.Count;

                var texInfo = TextureInfoList[index];
                if (!string.IsNullOrWhiteSpace(texInfo.diffuse))
                {
                    TextureLoader.Instance.GetTextureAndDoAction(
                        texInfo.diffuse,
                        (Texture2D tex) => material.SetTexture("_MainTex", tex));
                }
                if (!string.IsNullOrWhiteSpace(texInfo.normal))
                {
                    TextureLoader.Instance.GetTextureAndDoAction(
                        texInfo.normal,
                        (Texture2D tex) => material.SetTexture("_NorTex", tex));
                }
                if (!string.IsNullOrWhiteSpace(texInfo.asg))
                {
                    TextureLoader.Instance.GetTextureAndDoAction(
                        texInfo.asg,
                        (Texture2D tex) => material.SetTexture("_AsgTex", tex));
                }
            }
        }


        /// <summary>
        /// loads models, materials, ... based on info in PartData
        /// </summary>
        public override void LoadMesh()
        {
            try
            {
                var lod = partData.Renderable.LodList.First();

                Scene meshScene = assimpImporter.ImportFile(PathResolver.ResolvePath(lod.Mesh, this.mod?.ModFolderPath));
                this.subMeshes = meshScene.Meshes.Select(mesh => ConvertMesh(mesh)).ToArray();


                if (lod.SubMeshList != null)
                {
                    this.materials = lod.SubMeshList.Select(submesh => submesh.Material).ToArray();
                }
                if (lod.SubMeshMap != null)
                {
                    this.materials = meshScene.Materials.Select(material => lod.SubMeshMap[material.Name]?.Material).ToArray();
                }

                if (this.materials == null || this.materials.Length == 0)
                    this.materials = Enumerable.Repeat(string.Empty, this.subMeshes.Length).ToArray();

                if (lod.Pose0 != null && false)
                {
                    Scene pose0Scene = assimpImporter.ImportFile(PathResolver.ResolvePath(lod.Pose0, this.mod?.ModFolderPath));
                    this.pose0 = pose0Scene.Meshes.Select(mesh => ConvertMesh(mesh)).ToArray();
                }
                if (lod.Pose1 != null && false)
                {
                    Scene pose1Scene = assimpImporter.ImportFile(PathResolver.ResolvePath(lod.Pose1, this.mod?.ModFolderPath));
                    this.pose1 = pose1Scene.Meshes.Select(mesh => ConvertMesh(mesh)).ToArray();
                }
                if (lod.Pose2 != null && false)
                {
                    Scene pose2Scene = assimpImporter.ImportFile(PathResolver.ResolvePath(lod.Pose2, this.mod?.ModFolderPath));
                    this.pose2 = pose2Scene.Meshes.Select(mesh => ConvertMesh(mesh)).ToArray();
                }
            }
            catch (Exception e)
            {
                Debug.LogException(new Exception($"\nFailed loading model for part {partData.Uuid}", e));
                this.subMeshes = Array.Empty<UnityEngine.Mesh>();
                this.materials = Array.Empty<string>();
                // use cuboid from prefab, stretch if bounds found in partdata
                // use diffuse & normal from prefab
            }
        }

        public override void LoadTextures()
        {
            try
            {
                var lod = partData.Renderable.LodList.First();
                Scene meshScene = assimpImporter.ImportFile(PathResolver.ResolvePath(lod.Mesh, this.mod?.ModFolderPath));

                //var transparanttga = PathResolver.ResolvePath("$GAME_DATA/Textures/transparent.tga");
                //var nonortga = PathResolver.ResolvePath("$GAME_DATA/Textures/nonor_nor.tga");

                this.TextureInfoList = new List<TextureInfo>();
                
                if (lod.SubMeshList != null)
                {
                    foreach (SubMesh subMesh in lod.SubMeshList)
                    {
                        string dif = subMesh.TextureList.Count > 0 ? PathResolver.ResolvePath(subMesh.TextureList[0], mod?.ModFolderPath) : null;// : transparanttga;
                        string asg = subMesh.TextureList.Count > 1 ? PathResolver.ResolvePath(subMesh.TextureList[1], mod?.ModFolderPath) : null;// : transparanttga;
                        string nor = subMesh.TextureList.Count > 2 ? PathResolver.ResolvePath(subMesh.TextureList[2], mod?.ModFolderPath) : null;// : nonortga;

                        if (!File.Exists(dif)) dif = null; //transparanttga;
                        if (!File.Exists(asg)) asg = null; //transparanttga;
                        if (!File.Exists(nor)) nor = null; //nonortga;

                        TextureInfoList.Add(new TextureInfo()
                        {
                            diffuse = dif,
                            asg = asg,
                            normal = nor
                        });
                    }
                }
                if (lod.SubMeshMap != null)
                {
                    foreach (var material in meshScene.Materials)
                    {
                        if (lod.SubMeshMap.TryGetValue(material.Name, out SubMesh subMesh))
                        {
                            string dif = subMesh.TextureList.Count > 0 ? PathResolver.ResolvePath(subMesh.TextureList[0], mod?.ModFolderPath) : null;// : transparanttga;
                            string asg = subMesh.TextureList.Count > 1 ? PathResolver.ResolvePath(subMesh.TextureList[1], mod?.ModFolderPath) : null;// : transparanttga;
                            string nor = subMesh.TextureList.Count > 2 ? PathResolver.ResolvePath(subMesh.TextureList[2], mod?.ModFolderPath) : null;// : nonortga;

                            if (!File.Exists(dif)) dif = null; //transparanttga;
                            if (!File.Exists(asg)) asg = null; //transparanttga;
                            if (!File.Exists(nor)) nor = null; //nonortga;

                            TextureInfoList.Add(new TextureInfo()
                            {
                                diffuse = dif,
                                asg = asg,
                                normal = nor
                            });
                        }
                    }
                }
            }
            catch(Exception e)
            {
                Debug.LogException(new Exception($"\nFailed loading textures for part {partData.Uuid}", e));
                this.TextureInfoList = new List<TextureInfo>();
            }
        }

        protected UnityEngine.Mesh ConvertMesh(Assimp.Mesh mesh)
        {
            UnityEngine.Mesh unityMesh = new UnityEngine.Mesh
            {
                vertices = mesh.Vertices.Select(v => new Vector3(v.X, v.Z, v.Y)).ToArray(), // -x, y, z
                triangles = GetTriangles(mesh.Faces).ToArray(),
                normals = mesh.Normals?.Select(n => new Vector3(n.X, n.Z, n.Y)).ToArray(),  // -x, y, z
                //tangents = mesh.Tangents?.Select(t => new Vector4(t.X, t.Y, t.Z, 1)).ToArray()
            };
            for (int i = 0; i < mesh.TextureCoordinateChannelCount && i < 8; i++)
            {
                unityMesh.SetUVs(i, mesh.TextureCoordinateChannels[i]?.Select(coord => new Vector2(coord.X, coord.Y)).ToArray());
            }
            return unityMesh;
        }

        protected IEnumerable<int> GetTriangles(List<Face> faces)
        {
            foreach (Face face in faces)
            {
                for(int i = 1; i+1 < face.IndexCount; i++)
                {
                    yield return face.Indices[i+1];
                    yield return face.Indices[i];
                    yield return face.Indices[0];
                }
            }
        }

        public override int GetWeight(int volume)
        {
            throw new NotImplementedException();
        }
    }
}
