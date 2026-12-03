using Assets.Scripts.Model.Data;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Assets.Scripts.Model.Unity;
using UnityEngine;

namespace Assets.Scripts.Context
{
    public class BlueprintContext
    {
        public BlueprintData Blueprint { get; set; }
        public DescriptionData Description { get; set; }
        internal bool DescriptionWasGenerated { get; private set; }
        public Texture2D Icon { get; set; }

        public string BlueprintFolderPath { get; protected set; }
        public DateTime LastEditDateTime { get; protected set; }

        public BlueprintButton btn;

        public static BlueprintContext FromBlueprintPath(string path)
        {
            return FromFolderPath(Directory.GetParent(path)?.FullName);
        }

        public static BlueprintContext FromFolderPath(string path)
        {
            if (!Directory.Exists(path))
            {
                throw new DirectoryNotFoundException($"Blueprint folder does not exist! {path}");
            }
            if (!File.Exists($"{path}/blueprint.json"))
            {
                Debug.LogError($"Blueprint file does not exist! {path}/blueprint.json");
            }
            if (!File.Exists($"{path}/description.json"))
            {
                Debug.LogWarning($"Description file does not exist! {path}/description.json");
            }

            return new BlueprintContext
            {
                BlueprintFolderPath = path,
                LastEditDateTime = Directory.GetLastAccessTime(path)
            };
        }


        public BlueprintData LoadBlueprint()
        {
            try
            {
                Blueprint = ReadBlueprintData();
                return Blueprint;
            }
            catch (Exception e)
            {
                if (btn != null)
                    GameObject.Destroy(btn.gameObject);
                throw new Exception($"Could not load {this.BlueprintFolderPath}/blueprint.json", e);
            }
        }

        internal BlueprintData ReadBlueprintData() => JsonConvert.DeserializeObject<BlueprintData>(
            File.ReadAllText(Path.Combine(BlueprintFolderPath, "blueprint.json")),
            new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });

        /// <summary>
        /// blueprint.json size in bytes.
        /// </summary>
        /// <returns></returns>
        public long GetBlueprintSize()
        {
            try
            {
                return new System.IO.FileInfo($"{this.BlueprintFolderPath}/blueprint.json").Length;
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>
        /// description.json
        /// </summary>
        public void LoadDescription()
        {
            try
            {
                Description = JsonConvert.DeserializeObject<DescriptionData>(
                    File.ReadAllText(Path.Combine(BlueprintFolderPath, "description.json"))) ??
                    throw new InvalidDataException("The blueprint description is empty.");
                DescriptionWasGenerated = false;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not load {this.BlueprintFolderPath}/description.json, using generated description.\nError: {e}");
                Description = new DescriptionData()
                {
                    Description = "",
                    LocalId = Guid.NewGuid().ToString(),
                    Name = "未命名蓝图",
                    Type = "Blueprint"
                };
                DescriptionWasGenerated = true;
            }
        }

        public void LoadIcon()
        {
            Texture2D tex = new Texture2D(2,2);
            try
            {
                tex.LoadImage(File.ReadAllBytes($"{this.BlueprintFolderPath}/icon.png"));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not load {this.BlueprintFolderPath}/icon.png, using plain texture.\nError: {e}");
            }
            finally
            {
                this.Icon = tex;
            }
        }

        public async Task Refresh()
        {
            DateTime lastEditDateTime = Directory.GetLastAccessTime(this.BlueprintFolderPath);
            if (lastEditDateTime > this.LastEditDateTime)
            {
                this.LoadIcon();
                this.LoadDescription();
                BlueprintButton[] blueprintbuttons = Resources.FindObjectsOfTypeAll<Model.Unity.BlueprintButton>();
                blueprintbuttons.First(button => button.BlueprintContextReference == this).Initialize();
            }
            this.LastEditDateTime = lastEditDateTime;
            await Task.CompletedTask;
        }

        public void SaveBlueprintAs()
        {
            //create new path to save at
            SaveBlueprint();
        }

        public void SaveBlueprint()
        {

            string blueprintString = JsonConvert.SerializeObject(this.Blueprint, new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore,
                Formatting = Formatting.None
            });

            string targetPath = Path.Combine(BlueprintFolderPath, "blueprint.json");
            string temporaryPath = Path.Combine(BlueprintFolderPath, ".blueprint-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temporaryPath, blueprintString);
                if (File.Exists(targetPath))
                    File.Replace(temporaryPath, targetPath, null);
                else
                    File.Move(temporaryPath, targetPath);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        public void SaveDescription()
        {
            string descriptionString = JsonConvert.SerializeObject(this.Description, new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Include,
                Formatting = Formatting.Indented
            });

            System.IO.File.WriteAllText($"{this.BlueprintFolderPath}/description.json", descriptionString);
            DescriptionWasGenerated = false;
        }

        public void Delete()
        {
            Directory.Delete(BlueprintFolderPath, true);
        }
    }
}
