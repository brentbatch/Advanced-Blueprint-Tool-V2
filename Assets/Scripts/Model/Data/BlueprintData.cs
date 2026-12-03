using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;

namespace Assets.Scripts.Model.Data
{
    public abstract class BlueprintRecord
    {
        [JsonExtensionData]
        public IDictionary<string, JToken> AdditionalData { get; set; }
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class BlueprintData : BlueprintRecord
    {
        [JsonProperty("bodies")]
        public List<Body> Bodies { get; set; }

        [JsonProperty("joints")]
        public List<Joint> Joints { get; set; }

        [JsonProperty("version")]
        public int? Version { get; set; }
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Body : BlueprintRecord
    {
        [JsonProperty("childs")]
        public List<Child> Childs { get; set; }
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Child : BlueprintRecord
    {
        [JsonProperty("bounds")]
        public Bounds Bounds { get; set; }

        [JsonProperty("color")]
        public string Color { get; set; }

        [JsonProperty("joints")]
        public List<JointReference> Joints { get; set; }

        [JsonProperty("pos")]
        public Pos Pos { get; set; }

        [JsonProperty("shapeId")]
        public string ShapeId { get; set; }

        [JsonProperty("xaxis")]
        public int Xaxis { get; set; }

        [JsonProperty("zaxis")]
        public int Zaxis { get; set; }

        [JsonProperty("controller")]
        public JObject Controller { get; set; }
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Joint : BlueprintRecord // blueprint.joints[]
    {
        [JsonProperty("childA")]
        public int ChildA { get; set; } = -1;

        [JsonProperty("childB")]
        public int ChildB { get; set; } = -1;

        [JsonProperty("color")]
        public string Color { get; set; }

        [JsonProperty("controller")]
        public JObject Controller { get; set; }

        [JsonProperty("id")]
        public int Id { get; set; }

        [JsonProperty("posA")]
        public Pos PosA { get; set; }

        [JsonProperty("posB")]
        public Pos PosB { get; set; }

        [JsonProperty("shapeId")]
        public string ShapeId { get; set; }

        [JsonProperty("xaxisA")]
        public int XaxisA { get; set; }

        [JsonProperty("xaxisB")]
        public int XaxisB { get; set; }

        [JsonProperty("zaxisA")]
        public int ZaxisA { get; set; }

        [JsonProperty("zaxisB")]
        public int ZaxisB { get; set; }
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class JointReference : BlueprintRecord // child.joints[]
    {
        [JsonProperty("id")]
        public int Id { get; set; }
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Pos : BlueprintRecord
    {
        [JsonProperty("x")]
        public int X { get; set; }

        [JsonProperty("y")]
        public int Y { get; set; }

        [JsonProperty("z")]
        public int Z { get; set; }
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Bounds : BlueprintRecord
    {
        [JsonProperty("x")]
        public int X { get; set; }

        [JsonProperty("y")]
        public int Y { get; set; }

        [JsonProperty("z")]
        public int Z { get; set; }
    }
}
