using Assets.Scripts.Context;
using Assets.Scripts.Loaders;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Unity;
using Newtonsoft.Json.Linq;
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
    public class Block : Shape
    {
        private static Mesh wedgeMesh;

        public BlockData blockData;
        internal bool IsWedge { get; }

        public Block(BlockData blockData, ModContext mod = null, bool isWedge = false) : base(mod)
        {
            this.blockData = blockData;
            IsWedge = isWedge;
        }

        public override GameObject Instantiate(Transform parent)
        {
            var gameObject = UnityEngine.Object.Instantiate(GameController.Instance.Block, parent);

            GameObject subMeshGameObject = UnityEngine.Object.Instantiate(GameController.Instance.Cube, gameObject.transform);

            subMeshGameObject.transform.localPosition = Vector3.one * 0.5f;

            if (IsWedge)
            {
                if (wedgeMesh == null)
                    wedgeMesh = CreateWedgeMesh();
                subMeshGameObject.GetComponent<MeshFilter>().sharedMesh = wedgeMesh;
                var wedgeCollider = subMeshGameObject.AddComponent<MeshCollider>();
                wedgeCollider.convex = true;
                wedgeCollider.sharedMesh = wedgeMesh;

                // The root box still supplies local dimensions to the editor and the wire view.
                var bounds = gameObject.GetComponent<BoxCollider>();
                bounds.center = subMeshGameObject.transform.localPosition;
                bounds.enabled = false;
            }

            if (blockData.Glass == true || (IsWedge && blockData.Material == "Glass"))
            {
                subMeshGameObject.GetComponent<MeshRenderer>().material = new UnityEngine.Material(GameController.Instance.glassBlockMaterial);
                subMeshGameObject.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                subMeshGameObject.GetComponent<Renderer>().receiveShadows = false;
            }
            int tiling = blockData.Tiling?.Type == JTokenType.Integer ? Mathf.Max(1, (int)blockData.Tiling) : 1;
            subMeshGameObject.GetComponent<MeshRenderer>().material.SetFloat("_Tiling", 1f / tiling);
            return gameObject;
        }

        private static Mesh CreateWedgeMesh()
        {
            // Scrap Mechanic wedges extend along local X and slope in the local Y/Z plane.
            // The blueprint transform maps game Y/Z to Unity Z/Y, respectively.
            var a = new Vector3(-0.5f, -0.5f, -0.5f);
            var b = new Vector3(-0.5f, -0.5f, 0.5f);
            var c = new Vector3(-0.5f, 0.5f, -0.5f);
            var d = new Vector3(0.5f, -0.5f, -0.5f);
            var e = new Vector3(0.5f, -0.5f, 0.5f);
            var f = new Vector3(0.5f, 0.5f, -0.5f);
            var vertices = new List<Vector3>(18);
            var uv = new List<Vector2>(18);
            var triangles = new List<int>(24);

            void AddFace(params Vector3[] face)
            {
                int start = vertices.Count;
                vertices.AddRange(face);
                uv.Add(Vector2.zero);
                uv.Add(Vector2.right);
                uv.Add(face.Length == 3 ? Vector2.up : Vector2.one);
                triangles.AddRange(new[] { start, start + 1, start + 2 });
                if (face.Length == 4)
                {
                    uv.Add(Vector2.up);
                    triangles.AddRange(new[] { start, start + 2, start + 3 });
                }
            }

            AddFace(a, b, c);
            AddFace(d, f, e);
            AddFace(a, d, e, b);
            AddFace(a, c, f, d);
            AddFace(b, e, f, c);

            var mesh = new Mesh { name = "Wedge" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }


        public override void ApplyTextures(GameObject gameObject)
        {
            if (this.TextureInfoList == null)
                LoadTextures();

            if (TextureInfoList == null || TextureInfoList.Count == 0 || TextureLoader.Instance == null)
                return;

            MeshRenderer meshRenderer = gameObject.GetComponentInChildren<MeshRenderer>();
            if (meshRenderer == null)
                return;

            var material = meshRenderer.material;

            var texInfo = TextureInfoList[0];
            if (!string.IsNullOrWhiteSpace(texInfo.diffuse))
            {
                TextureLoader.Instance.GetTextureAndDoAction(
                    TextureInfoList[0].diffuse,
                    (Texture2D tex) => material.SetTexture("_MainTex", tex));
            }
            if (!string.IsNullOrWhiteSpace(texInfo.normal))
            {
                TextureLoader.Instance.GetTextureAndDoAction(
                    TextureInfoList[0].normal,
                    (Texture2D tex) => material.SetTexture("_NorTex", tex));
            }
            if (!string.IsNullOrWhiteSpace(texInfo.asg))
            {
                TextureLoader.Instance.GetTextureAndDoAction(
                    TextureInfoList[0].asg,
                    (Texture2D tex) => material.SetTexture("_AsgTex", tex));
            }
        }

        public override void LoadMesh()
        {
        }

        /// <summary>
        /// Loads texturepaths, ... based on BlockData
        /// </summary>
        public override void LoadTextures()
        {
            try
            {
                //var transparanttga = PathResolver.ResolvePath("$GAME_DATA/Textures/transparent.tga", mod?.ModFolderPath);
                //var nonortga = PathResolver.ResolvePath("$GAME_DATA/Textures/nonor_nor.tga", mod?.ModFolderPath);

                string ResolveTexture(int index, string fallback)
                {
                    string path = IsWedge && blockData.TextureList?.Count > index
                        ? blockData.TextureList[index]
                        : fallback;
                    return PathResolver.ResolvePath(path, mod?.ModFolderPath);
                }

                string dif = ResolveTexture(0, blockData.Dif);
                string asg = ResolveTexture(1, blockData.Asg);
                string nor = ResolveTexture(2, blockData.Nor);

                if (!File.Exists(dif)) dif = null; //transparanttga;
                if (!File.Exists(asg)) asg = null; //transparanttga;
                if (!File.Exists(nor)) nor = null; //nonortga;

                TextureInfoList = new List<TextureInfo>()
                {
                    new TextureInfo()
                    {
                        diffuse = dif,
                        asg = asg,
                        normal = nor
                    }
                };
            }
            catch (Exception e)
            {
                Debug.LogException(new Exception($"\nAn error occurred when loading data for block {translation?.Title}", e));
                TextureInfoList = new List<TextureInfo>();
            }
        }

        public override int GetWeight(int volume)
        {
            throw new NotImplementedException();
        }
    }
}
