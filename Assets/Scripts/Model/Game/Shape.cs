using Assets.Scripts.Context;
using Assets.Scripts.Loaders;
using Assets.Scripts.Localization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Data = Assets.Scripts.Model.Data;

namespace Assets.Scripts.Model.Game
{
    public abstract class Shape
    {
        public ModContext mod; // null == "vanilla"
        private Data.TranslationData chineseTranslation;
        private Data.TranslationData englishTranslation;
        public Data.TranslationData translation => EditorLanguage.IsEnglish
            ? englishTranslation ?? chineseTranslation : chineseTranslation ?? englishTranslation;
        internal bool IsPlaceholder { get; private set; }

        public UnityEngine.Mesh[] subMeshes;
        public List<TextureInfo> TextureInfoList;

        public Shape(ModContext mod)
        {
            this.mod = mod;
        }

        internal void AddTranslation(bool english, Data.TranslationData item)
        {
            if (english)
                englishTranslation ??= item;
            else
                chineseTranslation ??= item;
        }

        internal static Shape CreateBlank(Data.Child child)
        {
            if (child.Bounds == null)
            {
                Data.PartData partData = new Data.PartData()
                {
                    Uuid = child.ShapeId,
                    RenderableObject = JObject.FromObject(new Data.Renderable()
                    {
                        LodList = new List<Data.Lod>()
                        {
                            new Data.Lod()
                            {
                                SubMeshList = new List<Data.SubMesh>()
                                {
                                    new Data.SubMesh()
                                    {
                                        TextureList = new List<string>()
                                        {
                                            "$GAME_DATA/Textures/error.tga"
                                        },
                                        Material = "PoseAnimDifAsgNor"
                                    }
                                },
                                Mesh = "$GAME_DATA/Mesh/cube.mesh"
                            }
                        }
                    }),
                    Color = "df7000",
                    Density = 250, // default ?
                    Box = new Data.Box() { X = 1, Y = 1, Z = 1 },
                };

                return new Part(partData) { IsPlaceholder = true };
            }
            else
            {
                Data.BlockData blockData = new Data.BlockData()
                {
                    Uuid = child.ShapeId,
                    Dif = "$GAME_DATA/Textures/error.tga",
                    Color = "df7000",
                    Density = 250,
                    Tiling = 1
                };
                return new Block(blockData) { IsPlaceholder = true };
            }

        }
        internal static Shape CreateBlank(Data.Joint joint)
        {
            Debug.LogWarning($"Could not find part/block for joint {joint.ShapeId}. Using a placeholder block.");
            Data.BlockData blockData = new Data.BlockData()
            {
                Uuid = joint.ShapeId,
                Dif = "$GAME_DATA/Textures/error.tga",
                Color = "df7000",
                Density = 250,
                Tiling = 1
            };
            return new Block(blockData) { IsPlaceholder = true };
        }

        public abstract GameObject Instantiate(Transform parent);
        public abstract void ApplyTextures(GameObject gameObject);

        public abstract void LoadMesh();
        public abstract void LoadTextures();

        public abstract int GetWeight(int volume);
    }
}
