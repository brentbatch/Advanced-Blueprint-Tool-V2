using Assimp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using System.IO;
using System.Collections;
using Newtonsoft.Json;
using Assets.Scripts.Model.Data;
using System.Collections.Concurrent;
using System.Diagnostics;
using Assets.Scripts.Model.Game;
using Assets.Scripts.Context;
using Joint = Assets.Scripts.Model.Data.Joint;
using System.Threading;
using Assets.Scripts.Resolver;
using Assets.Scripts.Util;
using Debug = UnityEngine.Debug;

namespace Assets.Scripts.Loaders
{
    public class PartLoader : MonoBehaviour
    {
        public static PartLoader Instance;

        public static readonly ConcurrentDictionary<string, Shape> loadedShapes = new ConcurrentDictionary<string, Shape>();
        public static readonly ConcurrentDictionary<string, ModContext> mods = new ConcurrentDictionary<string, ModContext>();

        public void Awake()
        {
            if (Instance == null) // stupid singleton to make materials available anywhere
                Instance = this;
        }

        public void Start()
        {
            DoLoadParts();
            var t = new Thread(() =>
            {
                //PreLoadPartMeshes();
            });
            t.Start();
            //StartCoroutine(nameof(PreLoadPartTextures));
        }

        public void DoLoadParts()
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            Stopwatch incrementalWatch = Stopwatch.StartNew();
            // vanilla shapes/blocks:
            string basePath = PathResolver.ResolvePath("$game_data");
            LoadVanilla(basePath);
            Debug.Log($"Finished Loading parts - Vanilla Game in {incrementalWatch.ElapsedMilliseconds} ms");
            incrementalWatch.Restart();

            basePath = PathResolver.ResolvePath("$survival_data");
            LoadVanilla(basePath);
            Debug.Log($"Finished Loading parts - Vanilla Survival in {incrementalWatch.ElapsedMilliseconds} ms");
            incrementalWatch.Restart();

            basePath = PathResolver.ResolvePath("$challenge_data");
            LoadVanilla(basePath);
            Debug.Log($"Finished Loading parts - Vanilla Challenge in {incrementalWatch.ElapsedMilliseconds} ms");
            incrementalWatch.Restart();

            // workshop mods:
            string appdataModsPath = Path.Combine(PathResolver.WorkShopPath);
            LoadMods(appdataModsPath);
            Debug.Log($"Finished Loading mods - Workshop in {incrementalWatch.ElapsedMilliseconds} ms");
            incrementalWatch.Restart();

            // appdata mods:
            string localModsPath = Path.Combine(PathResolver.ScrapMechanicAppdataUserPath, "Mods");
            LoadMods(localModsPath);
            Debug.Log($"Finished Loading mods - Appdata in {incrementalWatch.ElapsedMilliseconds} ms");

            Debug.Log($"Finished Loading parts in {stopwatch.ElapsedMilliseconds} ms");
            incrementalWatch.Stop();
            stopwatch.Stop();
        }

        IEnumerator PreLoadPartTextures() // needs to run threaded!!!!!
        {
            Debug.Log($"start preloading part meshes");
            int i = 0;
            int length = loadedShapes.Count;
            var enumerator = loadedShapes.GetEnumerator();
            while (enumerator.MoveNext())
            {
                enumerator.Current.Value.LoadTextures();
                yield return null;
                Debug.Log($"preloaded {i++}/{length} shapes");
            }
        }

        
        public void LoadVanilla(string basePath)
        {
            string shapeSetFilePath = PathLookup.Transform(Path.Combine(basePath, "Objects/Database/shapesets.json"));

            var shapeSets = JsonConvert.DeserializeObject<ShapeSetListData>(File.ReadAllText(shapeSetFilePath));
            if (shapeSets?.ShapeSetList == null)
            {
                Debug.LogWarning($"No shape sets found in {shapeSetFilePath}");
                return;
            }

            Parallel.ForEach(shapeSets.ShapeSetList,
                partListPath =>
                {
                    var partListFilePath = PathResolver.ResolvePath(partListPath);
                    try
                    {
                        var partListData = JsonConvert.DeserializeObject<PartListData>(File.ReadAllText(partListFilePath));
                        LoadShapes(partListData);
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(new Exception($"\nCould not load vanilla partlist/blocklist", e));
                    }
                });
            LoadLanguageFiles(Path.Combine(basePath, "Gui/Language"));
        }

        public void LoadMods(string modsPath)
        {
            if (Directory.Exists(modsPath))
            {
                foreach (string localModPath in Directory.GetDirectories(modsPath))
                {
                    if (!ModContext.IsValidModPath(localModPath))
                    {
                        // Debug.LogWarning($"Invalid mod path, skipping {localModPath}"); // there are also blueprints in this folder
                        continue;
                    }
                    var mod = ModContext.FromFolderPath(localModPath);
                    if (mods.ContainsKey(mod.Description.LocalId))
                    {
                        Debug.LogWarning($"This mod is already loaded, skipping {localModPath}");
                    }
                    else
                    {
                        mods.TryAdd(mod.Description.LocalId, mod);
                        mod.LoadModShapes();
                        LoadLanguageFiles(Path.Combine(mod.ModFolderPath, "Gui", "Language"));
                    }
                }
            }
        }

        public static void LoadShapes(PartListData partListData, ModContext mod = null) // modUuid can be "vanilla"
        {
            if (partListData == null)
                return;

            if (partListData.PartList != null)
                Parallel.ForEach(partListData.PartList, partData =>
                {
                    try
                    {
                        var part = new Part(partData, mod);
                        loadedShapes.TryAdd(partData.Uuid, part);
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(new Exception($"\nCould not load part {partData?.Uuid}", e));
                    }
                });

            LoadBlocks(partListData.BlockList, mod, isWedge: false);
            LoadBlocks(partListData.WedgeList, mod, isWedge: true);
        }

        private static void LoadBlocks(List<BlockData> blocks, ModContext mod, bool isWedge)
        {
            if (blocks == null)
                return;

            Parallel.ForEach(blocks, blockData =>
            {
                try
                {
                    var block = new Block(blockData, mod, isWedge);
                    loadedShapes.TryAdd(blockData.Uuid, block);
                }
                catch (Exception e)
                {
                    Debug.LogException(new Exception($"\nCould not load block {blockData?.Uuid}", e));
                }
            });
        }

        public static void LoadLanguageFiles(string languageFolderPath)
        {
            foreach (string language in new[] { "Chinese", "English" })
            {
                string folder = PathLookup.Transform(Path.Combine(languageFolderPath, language));
                if (!Directory.Exists(folder))
                    continue;

                foreach (string languageFile in Directory.GetFiles(folder, "*.json"))
                {
                    if (Path.GetFileName(languageFile).IndexOf("inventory", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    try
                    {
                        LanguageData items = JsonConvert.DeserializeObject<LanguageData>(File.ReadAllText(languageFile));
                        if (items == null)
                            continue;
                        foreach (var item in items)
                        {
                            if (string.IsNullOrWhiteSpace(item.Value?.Title))
                                continue;
                            if (loadedShapes.TryGetValue(item.Key, out Shape shape))
                                shape.AddTranslation(language == "English", item.Value);
                        }
                    }
                    catch (Exception error)
                    {
                        Debug.LogWarning($"Could not read part names from {languageFile}: {error.Message}");
                    }
                }
            }
        }


        internal static bool IsKnownShape(string uuid) => !string.IsNullOrEmpty(uuid) &&
            loadedShapes.TryGetValue(uuid, out Shape shape) && !shape.IsPlaceholder;

        public static Shape GetShape(Child child)
        {
            var shape = loadedShapes.GetOrAdd(child.ShapeId, 
                (key) => Shape.CreateBlank(child));
            return shape;
        }

        public static Shape GetJoint(Joint joint)
        {
            var shape = loadedShapes.GetOrAdd(joint.ShapeId, 
                (key) => Shape.CreateBlank(joint));
            return shape;
        }

    }
}
