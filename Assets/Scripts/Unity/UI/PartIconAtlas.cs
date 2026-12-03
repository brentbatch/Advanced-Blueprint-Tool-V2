using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Assets.Scripts.Resolver;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class PartIconAtlas : IDisposable
    {
        private readonly Dictionary<string, (string File, Rect Pixels)> icons =
            new Dictionary<string, (string, Rect)>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        private bool indexed;

        public bool SetIcon(RawImage image, string id)
        {
            if (!indexed)
            {
                indexed = true;
                Index(PathResolver.ResolvePath("$GAME_DATA/Gui/IconMap.xml"));
                Index(PathResolver.ResolvePath("$SURVIVAL_DATA/Gui/IconMapSurvival.xml"));
            }
            if (id == null || !icons.TryGetValue(id, out var icon))
                return false;
            if (!textures.TryGetValue(icon.File, out Texture2D atlas))
            {
                atlas = ReadTexture(icon.File);
                textures.Add(icon.File, atlas);
            }
            Rect pixels = icon.Pixels;
            if (atlas == null || pixels.xMax > atlas.width || pixels.yMax > atlas.height)
                return false;
            image.texture = atlas;
            image.uvRect = new Rect(pixels.x / atlas.width, 1f - pixels.yMax / atlas.height,
                pixels.width / atlas.width, pixels.height / atlas.height);
            return true;
        }

        private void Index(string file)
        {
            if (!File.Exists(file))
                return;
            try
            {
                foreach (XElement group in XDocument.Load(file).Descendants("Group"))
                {
                    string texture = (string)group.Attribute("texture");
                    if (string.IsNullOrEmpty(texture) || !ParsePair((string)group.Attribute("size"), out float width, out float height))
                        continue;
                    string image = Path.Combine(Path.GetDirectoryName(file), Path.GetFileName(texture));
                    foreach (XElement item in group.Elements("Index"))
                    {
                        string id = (string)item.Attribute("name");
                        if (!string.IsNullOrEmpty(id) && ParsePair((string)item.Element("Frame")?.Attribute("point"), out float x, out float y))
                            icons.TryAdd(id, (image, new Rect(x, y, width, height)));
                    }
                }
            }
            catch (Exception error) when (error is IOException || error is System.Xml.XmlException)
            {
                Debug.LogWarning("Could not read Scrap Mechanic part icons: " + error.Message);
            }
        }

        private static bool ParsePair(string value, out float first, out float second)
        {
            first = second = 0f;
            string[] pair = value?.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return pair?.Length == 2 && float.TryParse(pair[0], out first) && float.TryParse(pair[1], out second);
        }

        private static Texture2D ReadTexture(string file)
        {
            if (!File.Exists(file))
                return null;
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            image.wrapMode = TextureWrapMode.Clamp;
            try
            {
                if (image.LoadImage(File.ReadAllBytes(file), markNonReadable: true))
                    return image;
            }
            catch (IOException error)
            {
                Debug.LogWarning("Could not open a part icon atlas: " + error.Message);
            }
            Object.Destroy(image);
            return null;
        }

        public void Dispose()
        {
            foreach (Texture2D texture in textures.Values)
            {
                if (texture != null)
                    Object.Destroy(texture);
            }
            textures.Clear();
        }
    }
}
