using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Assets.Scripts.Localization;
using Newtonsoft.Json.Linq;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Model.Data
{
    internal sealed class PartParameterException : FormatException
    {
        public UiText Text { get; }

        public PartParameterException(UiText text) : base(text.ToString()) => Text = text;
    }

    internal sealed class PartParameter
    {
        public UiText Group { get; }
        public UiText Label { get; }
        public JToken Value { get; }
        public UiText[] Options { get; }
        public bool IsBoolean { get; }

        private readonly JObject owner;
        private readonly string key;
        private readonly JTokenType type;
        private readonly double? minimum;
        private readonly double? maximum;
        private readonly bool isColor;
        private readonly Action<JToken> onWrite;

        public PartParameter(UiText group, UiText label, JObject owner, string key, JToken value,
            JTokenType type, double? minimum = null, double? maximum = null, UiText[] options = null,
            bool isColor = false, Action<JToken> onWrite = null)
        {
            Group = group;
            Label = label;
            Value = value;
            Options = options;
            IsBoolean = type == JTokenType.Boolean;
            this.owner = owner;
            this.key = key;
            this.type = type;
            this.minimum = minimum;
            this.maximum = maximum;
            this.isColor = isColor;
            this.onWrite = onWrite;
        }

        public string InputText
        {
            get
            {
                if (IsBoolean)
                    return (Value.Type == JTokenType.Boolean ? Value.Value<bool>() : Value.Value<double>() != 0) ? "1" : "0";

                return ((JValue)Value).ToString(CultureInfo.InvariantCulture);
            }
        }

        public JToken Parse(string text)
        {
            if (IsBoolean)
            {
                bool enabled = text == "1";
                return Value.Type == JTokenType.Integer ? new JValue(enabled ? 1 : 0) :
                    Value.Type == JTokenType.Float ? new JValue(enabled ? 1d : 0d) : new JValue(enabled);
            }

            if (isColor)
            {
                string hex = text.Trim().TrimStart('#');
                if (hex.Length != 6 || !hex.All(Uri.IsHexDigit))
                    throw new PartParameterException(Format($"{Label}需要 6 位十六进制颜色，例如 FFFFFF。"));
                return new JValue(hex.ToUpperInvariant());
            }

            if (type == JTokenType.Integer)
            {
                if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer))
                    throw new PartParameterException(Format($"{Label}需要输入整数。"));
                CheckRange(integer);
                return new JValue(integer);
            }

            if (type == JTokenType.Float)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ||
                    double.IsNaN(number) || double.IsInfinity(number))
                    throw new PartParameterException(Format($"{Label}需要输入有效数字。"));
                CheckRange(number);
                return new JValue(number);
            }

            return new JValue(text);
        }

        public void Write(JToken value)
        {
            if (owner != null)
                owner[key] = value;
            onWrite?.Invoke(value);
        }

        private void CheckRange(double number)
        {
            if (minimum.HasValue && number < minimum.Value)
                throw new PartParameterException(Format($"{Label}至少为 {minimum.Value:g}。"));
            if (maximum.HasValue && number > maximum.Value)
                throw new PartParameterException(Format($"{Label}最多为 {maximum.Value:g}。"));
        }
    }

    internal static class PartParameters
    {
        private static readonly UiText[] LogicModes = { "与 AND", "或 OR", "异或 XOR", "与非 NAND", "或非 NOR", "同或 XNOR" };
        private static readonly UiText[] OnOff = { "关闭", "开启" };
        private static readonly UiText[] SensorModes = { "开关", "按钮" };
        private static readonly UiText[] Direction = { "正向", "反向" };

        public static IReadOnlyList<PartParameter> GetFields(JObject data, PartData part)
        {
            var fields = new List<PartParameter>();
            var described = new HashSet<string> { "id", "data", "joints", "controllers", "steering", "containers" };

            PartParameter Create(UiText group, JObject owner, string key, UiText label, JToken fallback = null,
                double? min = null, double? max = null, UiText[] options = null,
                bool boolean = false, bool color = false, Action<JToken> onWrite = null)
            {
                JToken value = owner[key];
                if (value == null || value.Type == JTokenType.Null)
                    value = fallback;
                if (value == null || !IsScalar(value))
                    return null;

                if (boolean && value.Type is not (JTokenType.Boolean or JTokenType.Integer or JTokenType.Float))
                    return null;
                JTokenType type = boolean ? JTokenType.Boolean : options != null ? JTokenType.Integer : value.Type;
                return new PartParameter(group, label, owner, key, value, type,
                    min, max, options ?? (boolean ? OnOff : null), color, onWrite);
            }

            void Add(UiText group, string key, UiText label, JToken fallback = null, double? min = null,
                double? max = null, UiText[] options = null, bool boolean = false, bool color = false)
            {
                described.Add(key);
                PartParameter field = Create(group, data, key, label, fallback, min, max, options, boolean, color);
                if (field != null)
                    fields.Add(field);
            }

            bool AddScriptedOption(UiText group, UiText label, string key, int defaultValue, UiText[] options,
                int offset = 0, Action<int> onWrite = null)
            {
                JToken saved = data["data"];
                if (saved != null && saved.Type is not (JTokenType.String or JTokenType.Null))
                    return false;
                if (!LuaIntegerStorage.TryRead((string)saved, key, defaultValue, out LuaIntegerStorage storage))
                    return false;

                fields.Add(new PartParameter(group, label, null, null, new JValue((long)storage.Value - offset),
                    JTokenType.Integer, 0, options.Length - 1, options, onWrite: setting =>
                    {
                        int value = (int)setting;
                        data["data"] = storage.WithValue(value + offset);
                        onWrite?.Invoke(value);
                    }));
                return true;
            }

            bool Has(string tag) => part?.AdditionalData?.ContainsKey(tag) == true;
            bool sensor = part?.Sensor != null || Has("survivalSensor") ||
                (data.ContainsKey("range") && (data.ContainsKey("colorMode") || data.ContainsKey("buttonMode")));
            bool timer = part?.Timer != null;
            bool engine = part?.GasEngine != null || part?.ElectricEngine != null;
            bool piston = part?.Piston != null || Has("survivalPiston");
            bool thruster = part?.Thruster != null || Has("survivalThruster");
            Spring spring = part?.SurvivalSpring ?? part?.Spring;
            bool light = Has("spotlight") || data.ContainsKey("luminance") || data.ContainsKey("coneAngle");
            bool sequence = part?.Controller != null || Has("survivalSequence") ||
                data.ContainsKey("timePerFrame") || data.ContainsKey("playMode");

            if (sensor)
            {
                Add("传感器", "range", "检测距离（格）", 1, 0, int.MaxValue);
                Add("传感器", "buttonMode", "触发方式", true, options: SensorModes, boolean: true);
                Add("传感器", "audioEnabled", "触发声音", true, boolean: true);
                Add("传感器", "colorMode", "按颜色检测", false, boolean: true);
                Add("传感器", "color", "检测颜色", "FFFFFF", color: true);
            }

            Add("延时器", "seconds", "延迟（秒）", timer ? new JValue(0) : null, 0, int.MaxValue);
            Add("延时器", "ticks", "额外延迟（40 刻 = 1 秒）", timer ? new JValue(0) : null, 0, 40);
            if (part?.Logic != null)
                Add("逻辑", "mode", "逻辑模式", new JValue(0), 0, 5, LogicModes);
            Add("状态", "active", "保存时的开关状态", boolean: true);

            if (sequence)
            {
                Add("控制器", "playMode", "播放模式编号", min: 0, max: 2);
                Add("控制器", "timePerFrame", "每帧用时（秒）", min: 0);
            }

            int scriptedGears = ScriptedGearCount(part);
            if (scriptedGears > 0)
            {
                described.Add("gear");
                AddScriptedOption("引擎", "速度档位", "gearIdx", 1, GearOptions(scriptedGears), offset: 1);
            }
            else
            {
                int? gearCount = part?.GasEngine?.Gears?.Count ?? part?.ElectricEngine?.Gears?.Count;
                Add("引擎", "gear", "速度档位", engine ? new JValue(0) : null, 0, gearCount - 1,
                    gearCount > 0 ? GearOptions(gearCount.Value) : null);
            }
            int? powerLevels = part?.Thruster?.Levels?.Count;
            Add("推进器", "level", "功率档位", thruster ? new JValue(0) : null, 0, powerLevels - 1,
                LevelOptions(powerLevels));
            Add("活塞", "length", "伸出距离（格）", piston ? new JValue(part?.Piston?.DefaultRange ?? 0) : null,
                0, part?.Piston?.Length);
            int? pistonSpeeds = part?.Piston?.SpeedLevels?.Count;
            Add("活塞", "speed", "速度档位", piston ? new JValue(part?.Piston?.DefaultSpeedLevel ?? 0) : null,
                0, pistonSpeeds - 1, LevelOptions(pistonSpeeds));
            if (spring != null)
            {
                // Survival definitions specify the number of unlocked positions, indexed from zero.
                int? levels = spring.StiffnessLimit ?? spring.StiffnessLevels?.Count;
                Add("悬挂", "stiffnessLevel", "硬度档位", new JValue(spring.DefaultStiffnessLevel), 0,
                    levels - 1, LevelOptions(levels));
            }
            else
                described.Add("stiffnessLevel");

            if (light && !sensor)
            {
                Add("灯光", "color", "发光颜色", data.ContainsKey("luminance") ? new JValue("FFFFFF") : null, color: true);
                Add("灯光", "luminance", "亮度", Has("spotlight") ? part?.AdditionalData["spotlight"]?["defaultLuminance"] : null, 0, 255);
                Add("灯光", "coneAngle", "光束角度参数", min: 0);
            }
            UiText[] toneOptions = part?.Tone?.Audio is { Count: > 0 } sounds
                ? sounds.Select((audio, index) => ToneName(audio?.Event, index)).ToArray()
                : null;
            Add("音效", "audioIndex", "音色", toneOptions != null ? new JValue(0) : null,
                0, toneOptions?.Length - 1, toneOptions);

            bool hornPitch = false;
            if (part?.Scripted?.Classname == "Horn")
            {
                const int maxPitch = 10;
                JToken pitch = data["pitch"];
                bool legacyPitch = pitch?.Type is JTokenType.Integer or JTokenType.Float;
                int initialPitch = legacyPitch ? (int)Math.Round(pitch.Value<double>() * maxPitch) : 5;
                hornPitch = AddScriptedOption("喇叭", "音高档位", "sliderPos", initialPitch, LevelOptions(maxPitch + 1),
                    onWrite: legacyPitch ? setting => data["pitch"] = (double)setting / maxPitch : null);
            }
            if (hornPitch)
                described.Add("pitch");
            else
                Add("音效", "pitch", part?.Name == "obj_interactive_robotdrumhead" ? "鼓声设置（0–1）" : "音高（0–1）",
                    min: 0, max: 1);
            Add("音效", "volume", "音量（%）", min: 0, max: 100);
            if (!sensor)
                Add("音效", "audioEnabled", "声音", boolean: true);

            void AddNested(UiText group, JObject owner, string key, UiText label,
                bool boolean = false, UiText[] options = null, Action<JToken> onWrite = null)
            {
                PartParameter field = Create(group, owner, key, label, boolean: boolean, options: options, onWrite: onWrite);
                if (field != null)
                    fields.Add(field);
            }

            if (data["joints"] is JArray joints)
            {
                foreach (JObject joint in joints.OfType<JObject>())
                {
                    UiText group = Format($"关节 · ID {joint["id"]}");
                    AddNested(group, joint, "reverse", "方向", boolean: true, options: Direction);
                    JArray frames = joint["frames"] as JArray;
                    JObject frameZero = frames?.First as JObject;
                    bool sharesStart = joint["startAngle"] != null &&
                        JToken.DeepEquals(joint["startAngle"], frameZero?["targetAngle"]);
                    AddNested(group, joint, "startAngle", "起始角（°）",
                        onWrite: sharesStart ? angle => frameZero["targetAngle"] = angle.DeepClone() : null);
                    AddNested(group, joint, "endAngle", "结束角（°）");
                    if (frames != null)
                    {
                        for (int index = sharesStart ? 1 : 0; index < frames.Count; index++)
                        {
                            if (frames[index] is JObject frame)
                                AddNested(group, frame, "targetAngle", Format($"第 {index} 帧角度（°）"));
                        }
                    }
                }
            }

            if (data["steering"] is JArray steering)
            {
                foreach (JObject joint in steering.OfType<JObject>())
                {
                    UiText group = Format($"转向轴承 · ID {joint["id"]}");
                    AddNested(group, joint, "leftAngleLimit", "左转最大角（°）");
                    AddNested(group, joint, "rightAngleLimit", "右转最大角（°）");
                    AddNested(group, joint, "leftAngleSpeed", "左转速度");
                    AddNested(group, joint, "rightAngleSpeed", "右转速度");
                    AddNested(group, joint, "unlocked", "解锁", boolean: true);
                }
            }

            if (sequence && data["controllers"] is JArray outputs)
            {
                foreach (JObject output in outputs.OfType<JObject>())
                {
                    if (output["frames"] is not JArray frames)
                        continue;
                    UiText group = Format($"输出序列 · ID {output["id"]}");
                    for (int index = 0; index < frames.Count; index++)
                    {
                        if (frames[index] is JObject frame)
                            AddNested(group, frame, "setting", Format($"第 {index} 帧设定值"));
                    }
                }
            }

            foreach (JProperty property in data.Properties())
            {
                if (!described.Contains(property.Name) && IsScalar(property.Value))
                    Add("其他参数", property.Name, Live(() => property.Name), boolean: property.Value.Type == JTokenType.Boolean);
            }

            return fields;
        }

        private static bool IsScalar(JToken token) =>
            token.Type is JTokenType.Integer or JTokenType.Float or JTokenType.Boolean or JTokenType.String;

        private static UiText[] GearOptions(int count) =>
            Enumerable.Range(0, count).Select(gear => gear == 0 ? (UiText)"0 档（关闭）" : Format($"{gear} 档")).ToArray();

        private static UiText[] LevelOptions(int? count) => count is > 0 and <= 128
            ? Enumerable.Range(0, count.Value).Select(level => Format($"{level} 档")).ToArray()
            : null;

        private static UiText ToneName(string audioEvent, int index) => audioEvent switch
        {
            "Retrobass" or "Retrodrum" or "Retrovoice" or "Retrofmblip" => "复古",
            "Dancebass" or "Dancedrum" or "Dancepad" or "Dancevoice" => "舞蹈",
            _ => string.IsNullOrWhiteSpace(audioEvent) ? Format($"音色 {index + 1}") : (UiText)audioEvent
        };

        private static int ScriptedGearCount(PartData part)
        {
            if (part?.Scripted?.Classname is not ("GasEngine" or "ElectricEngine"))
                return 0;

            // The game slider counts include the zero-power position.
            return part.Name switch
            {
                "obj_scrap_gasengine" => 4,
                "obj_interactive_gasengine_01" or "obj_interactive_electricengine_01" => 5,
                "obj_interactive_gasengine_02" or "obj_interactive_electricengine_02" => 7,
                "obj_interactive_gasengine_03" or "obj_interactive_electricengine_03" => 9,
                "obj_interactive_gasengine_04" or "obj_interactive_electricengine_04" => 11,
                "obj_interactive_gasengine_05" or "obj_interactive_electricengine_05" or
                    "obj_survivalobject_gasengine" or "obj_survivalobject_electricengine" => 13,
                _ => 0
            };
        }
    }
}
