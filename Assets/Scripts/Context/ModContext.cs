using Assets.Scripts.Loaders;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Util;
using Newtonsoft.Json;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Context
{
    public class ModContext
    {
        public DescriptionData Description { get; set; }
        public string ModFolderPath { get; protected set; }

        public ConcurrentBag<string> partUuids = new ConcurrentBag<string>();


        public static bool IsValidModPath(string modPath) => 
            File.Exists(Path.Combine(modPath, "description.json")) &&
            Directory.Exists(PathLookup.Transform(Path.Combine(modPath, "Objects", "Database", "ShapeSets")));

        public static bool IsValidShapeListPath(string shapeListPath)
        {
            string extension = Path.GetExtension(shapeListPath).ToLowerInvariant();
            return extension == ".json" || extension == ".shapeset";
        }


        public static ModContext FromFolderPath(string path) => new ModContext()
            {
                ModFolderPath = path,
                Description = LoadDescription(path)
            };

        private static DescriptionData LoadDescription(string path)
        {
            // try to load the description.
            try
            {
                return JsonConvert.DeserializeObject<DescriptionData>(
                    File.ReadAllText($"{path}/description.json"));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Found a mod with unloadable description.json, creating replacement.\nError: {e}");
                var newguid = Guid.NewGuid().ToString();
                return new DescriptionData()
                {
                    Description = "unloadable mod description (deserialisation error)",
                    LocalId = newguid,
                    Name = $"Unnamed mod {newguid}"
                };
            }
        }


        public void LoadModShapes()
        {
            Parallel.ForEach(Directory.GetFiles(PathLookup.Transform(Path.Combine(this.ModFolderPath, "Objects", "Database", "ShapeSets"))),
                shapeListFilePath =>
                {
                    if (IsValidShapeListPath(shapeListFilePath))
                    {
                        try
                        {
                            foreach (PartListData partListData in DeserializeShapeLists(File.ReadAllText(shapeListFilePath)))
                            {
                                PartLoader.LoadShapes(partListData, this);

                                if (partListData.PartList != null)
                                    foreach (var part in partListData.PartList)
                                    {
                                        this.partUuids.Add(part.Uuid);
                                    }
                                if (partListData.BlockList != null)
                                    foreach (var block in partListData.BlockList)
                                    {
                                        this.partUuids.Add(block.Uuid);
                                    }
                                if (partListData.WedgeList != null)
                                    foreach (var wedge in partListData.WedgeList)
                                    {
                                        this.partUuids.Add(wedge.Uuid);
                                    }
                            }
                        }
                        catch (Exception e)
                        {
                            Debug.LogException(new Exception($"\nAn error occurred when trying to load mod data", e));
                        }
                    }
                });
        }

        private static IEnumerable<PartListData> DeserializeShapeLists(string text)
        {
            using (var stringReader = new StringReader(text))
            using (var jsonReader = new JsonTextReader(stringReader))
            {
                jsonReader.SupportMultipleContent = true;
                jsonReader.DateParseHandling = DateParseHandling.None;
                jsonReader.FloatParseHandling = FloatParseHandling.Double;

                JsonSerializer serializer = new JsonSerializer
                {
                    MissingMemberHandling = MissingMemberHandling.Ignore
                };

                while (jsonReader.Read())
                {
                    if (jsonReader.TokenType == JsonToken.Comment)
                        continue;

                    PartListData partListData = serializer.Deserialize<PartListData>(jsonReader);
                    if (partListData != null)
                        yield return partListData;
                }
            }
        }

        public string GetSteamURL()
        {
            throw new NotImplementedException();
        }
    }
}
