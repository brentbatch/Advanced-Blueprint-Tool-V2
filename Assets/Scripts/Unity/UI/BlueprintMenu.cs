using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Assets.Scripts.Context;
using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Loaders;
using Assets.Scripts.Localization;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Model.Game;
using Assets.Scripts.Model.Unity;
using Assets.Scripts.Operations;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Joint = Assets.Scripts.Model.Data.Joint;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    public class BlueprintMenu : MonoBehaviour
    {
        public static BlueprintButton SelectedBlueprintButton;
        public static BlueprintScript blueprintObject;
        private BlueprintContext loadedBlueprintContext;
        private BlueprintContext selectedContext;
        private BlueprintLibraryView library;

        private BlueprintContext Selected => selectedContext ?? SelectedBlueprintButton?.BlueprintContextReference;
        internal bool IsOpen => library != null && library.IsOpen;
        internal bool HasLoadedBlueprint => blueprintObject != null;

        private void Start()
        {
            foreach (Transform legacy in transform)
                legacy.gameObject.SetActive(false);
            BlueprintUi.ConfigureOverlay(GetComponent<Canvas>(), 10);
            library = new BlueprintLibraryView(this, transform);
        }

        private void OnDestroy() => library?.Dispose();

        internal void ToggleLibrary()
        {
            if (IsOpen)
                CloseLibrary();
            else
            {
                library.Open();
                GameController.CursorFocusUI(true);
            }
        }

        internal bool CloseLibrary()
        {
            if (!IsOpen)
                return false;
            library.Close();
            GameController.CursorFocusUI(false);
            return true;
        }

        internal void SelectBlueprint(BlueprintContext context)
        {
            SelectedBlueprintButton = null;
            selectedContext = context;
        }

        public void SelectBlueprintButton(BlueprintButton button)
        {
            SelectedBlueprintButton = button;
            selectedContext = button.BlueprintContextReference;
        }

        internal bool IsLoaded(BlueprintContext context) => blueprintObject != null && context != null &&
            string.Equals(context.BlueprintFolderPath, loadedBlueprintContext?.BlueprintFolderPath, StringComparison.OrdinalIgnoreCase);

        internal bool SaveInfo(string title, string description)
        {
            BlueprintContext context = Selected;
            if (context?.Description == null)
                return false;
            string originalTitle = context.Description.Name;
            string originalDescription = context.Description.Description;
            try
            {
                context.Description.Name = title;
                context.Description.Description = description;
                context.SaveDescription();
                GameController.Instance.messageController.WarningMessage("蓝图资料已保存。");
                return true;
            }
            catch (Exception error)
            {
                context.Description.Name = originalTitle;
                context.Description.Description = originalDescription;
                GameController.Instance.messageController.WarningMessage("无法保存蓝图资料。");
                Debug.LogException(error, this);
                return false;
            }
        }

        public void OpenBlueprintFilePath()
        {
            BlueprintContext context = Selected;
            if (context == null)
                return;
            try
            {
                Process.Start(new ProcessStartInfo(context.BlueprintFolderPath) { UseShellExecute = true });
            }
            catch (Exception error)
            {
                GameController.Instance.messageController.WarningMessage("无法打开蓝图文件夹。");
                Debug.LogException(error, this);
            }
        }

        public void OpenBlueprintSteam()
        {
            long id = Selected?.Description?.FileId ?? 0;
            if (id != 0)
                Application.OpenURL("https://steamcommunity.com/sharedfiles/filedetails/?id=" + id);
        }

        public void LoadSelectedBlueprint()
        {
            GameObject rootGameObject = null;
            try
            {
                BlueprintContext context = Selected;
                if (context == null)
                {
                    GameController.Instance.messageController.WarningMessage("请先选择一张蓝图。");
                    return;
                }

                Debug.Log("trying to load bp");

                BlueprintData blueprintData = context.LoadBlueprint();
                if (blueprintData?.Bodies == null)
                    throw new InvalidDataException("The blueprint does not contain a bodies collection.");


                rootGameObject = Instantiate(GameController.Instance.Blueprint);
                BlueprintScript blueprintScript = rootGameObject.GetComponent<BlueprintScript>();
                blueprintScript.SourceBlueprint = blueprintData;

                int shapeIdx = 0;

                foreach (var body in blueprintData.Bodies)
                {
                    GameObject bodyGameObject = Instantiate(GameController.Instance.Body, rootGameObject.transform);
                    BodyScript bodyScript = bodyGameObject.GetComponent<BodyScript>();
                    bodyScript.SourceBody = body;

                    blueprintScript.Bodies.Add(bodyScript);
                    foreach (var child in body.Childs)
                    {
                        ChildScript childScript = CreateChildObject(child, bodyGameObject);
                        childScript.shapeIdx = shapeIdx;
                        childScript.Body = bodyScript;

                        bodyScript.Childs.Add(childScript);
                        shapeIdx++;
                    }
                }
                if (blueprintData.Joints != null)
                {
                    foreach (var joint in blueprintData.Joints)
                    {
                        blueprintScript.Joints.Add(CreateJointObject(joint, rootGameObject));
                    }
                }

                ArrangeJointReferencesUsingData(blueprintScript, blueprintData);

                #region handle camera position
                PlayerController playerController = GameController.Instance.playerController;
                if (playerController.snapToCreation)
                {
                    Camera camera = playerController.gameObject.GetComponent<Camera>();
                    var center = blueprintScript.CalculateCenter();
                    var destination = center - camera.transform.forward * playerController.distanceToSnap;

                    var cameraState = playerController.m_TargetCameraState;

                    cameraState.x = destination.x;
                    cameraState.y = destination.y;
                    cameraState.z = destination.z;
                    //GameObject.Find("Sphere").transform.position = center;
                }
                #endregion

                ColorPicker.Cancel();
                GameController.Instance.EditorTools.Reset();
                SelectionGizmo.Instance?.CancelSelection();
                OperationInvoker.ClearOperations();
                if (blueprintObject != null)
                    Destroy(blueprintObject.gameObject);

                blueprintObject = blueprintScript;
                loadedBlueprintContext = context;
                Debug.Log("successfully loaded bp");
                CloseLibrary();
            }
            catch (Exception e)
            {
                GameController.Instance.messageController.WarningMessage("这张蓝图无法载入。", 4f);
                Debug.LogException(e, this);
                if(rootGameObject != null)
                {
                    Debug.Log("failed loading blueprint");
                    Destroy(rootGameObject);
                }
            }
        }

        /// <summary>
        /// click event that saves the blueprint
        /// </summary>
        public void SaveBlueprint() => SaveBlueprintTo(Selected);

        internal void SaveLoadedBlueprint() => SaveBlueprintTo(loadedBlueprintContext);

        internal void CheckSelectedBlueprint()
        {
            BlueprintContext context = Selected;
            if (context == null || IsLoaded(context))
            {
                CheckLoadedBlueprint();
                return;
            }

            var game = GameController.Instance;
            UiText title = Format($"蓝图检查 · {BlueprintName(context, "所选蓝图")}");
            try
            {
                game.EditorTools.ShowCheck(title, BlueprintCheck.Run(context.ReadBlueprintData()));
            }
            catch (Exception error)
            {
                game.EditorTools.ShowCheck(title,
                    new[] { new BlueprintIssue("文件无法读取", "请检查 blueprint.json 是否存在且格式正确。") });
                Debug.LogException(error, this);
            }
        }

        internal void CheckLoadedBlueprint()
        {
            var game = GameController.Instance;
            BlueprintScript creation = blueprintObject;
            if (creation == null)
            {
                game.messageController.WarningMessage("请先载入一张蓝图。");
                return;
            }
            try
            {
                game.EditorTools.ShowCheck("蓝图检查", BlueprintCheck.Run(creation.ToBlueprintData(), creation), creation);
            }
            catch (Exception error)
            {
                game.EditorTools.ShowCheck("蓝图检查", new[] { new BlueprintIssue("无法读取", "当前蓝图无法整理为保存数据。") });
                Debug.LogException(error, this);
            }
        }

        private void SaveBlueprintTo(BlueprintContext target)
        {
            var game = GameController.Instance;
            MessageController messageController = game.messageController;
            BlueprintScript creation = blueprintObject;
            if (creation == null || target == null)
            {
                messageController.WarningMessage("请先加载蓝图并选定保存目标。", 3);
                return;
            }

            BlueprintData snapshot;
            List<BlueprintIssue> issues;
            try
            {
                snapshot = creation.ToBlueprintData();
                issues = BlueprintCheck.Run(snapshot, creation);
            }
            catch (Exception error)
            {
                messageController.WarningMessage("无法整理蓝图的保存数据。", 4);
                Debug.LogException(error, this);
                return;
            }

            void Save()
            {
                if (creation == null || creation != blueprintObject)
                {
                    messageController.WarningMessage("当前蓝图已切换，请重新保存。");
                    return;
                }
                try
                {
                    target.Blueprint = snapshot;
                    target.SaveBlueprint();
                    messageController.WarningMessage("蓝图已保存。");
                }
                catch (Exception error)
                {
                    messageController.WarningMessage("无法保存蓝图，请查看运行日志。", 5);
                    Debug.LogException(error, this);
                }
            }

            UiText name = BlueprintName(target, "当前蓝图");
            if (issues.Count > 0)
                game.EditorTools.ShowCheck(Format($"保存前检查 · {name}"), issues, creation, Save);
            else
                messageController.YesNoMessage(Format($"将修改保存到「{name}」？"), yesAction: Save,
                    noAction: () => messageController.WarningMessage("已取消保存。", 2));
        }

        private static UiText BlueprintName(BlueprintContext context, UiText fallback)
        {
            if (context.DescriptionWasGenerated)
                return "未命名蓝图";
            string name = context.Description?.Name;
            return string.IsNullOrWhiteSpace(name) ? fallback : Live(() => name);
        }

        /// <summary>
        /// triggers when clicking 'delete'
        /// </summary>
        public void DeleteSelectedBlueprint()
        {
            BlueprintContext context = Selected;
            if (context == null)
                return;

            MessageController messages = GameController.Instance.messageController;
            UiText name = BlueprintName(context, "选中的蓝图");
            messages.YesNoMessage(Format($"删除「{name}」？"),
                yesAction: () =>
                {
                    try
                    {
                        context.Delete();
                        if (IsLoaded(context))
                            loadedBlueprintContext = null;
                        if (context == Selected)
                            SelectBlueprint(null);
                        library.Remove(context);
                        messages.WarningMessage("蓝图已删除。");
                    }
                    catch (Exception error)
                    {
                        messages.WarningMessage("无法删除这张蓝图。");
                        Debug.LogException(error, this);
                    }
                },
                noAction: null);
        }

        internal void ClearCreation()
        {
            if (blueprintObject == null)
                return;
            ColorPicker.Cancel();
            GameController.Instance.EditorTools.Reset();
            SelectionGizmo.Instance?.CancelSelection();
            OperationInvoker.ClearOperations();
            Destroy(blueprintObject.gameObject);
            blueprintObject = null;
            loadedBlueprintContext = null;
        }

        // todo: move methods below to separate class
        private ChildScript CreateChildObject(Child child, GameObject parent)
        {
            Shape shape = PartLoader.GetShape(child);

            GameObject GameObject = shape.Instantiate(parent.transform);

            ChildScript childScript = GameObject.AddComponent<ChildScript>();
            childScript.shape = shape;
            childScript.SourceChild = child;

            childScript.Controller = child.Controller;
            childScript.SetColor(child.Color);

            if (!GameController.Instance.potatoMode)
                shape.ApplyTextures(GameObject);

            if (shape is Block && child.Bounds != null)
            {
                childScript.SetBlueprintBounds(child.Bounds);
            }

            childScript.SetBlueprintPosition(child.Pos);
            childScript.SetBlueprintRotation(child.Xaxis, child.Zaxis);


            return childScript;
        }

        private JointScript CreateJointObject(Joint joint, GameObject parent)
        {
            Shape shape = PartLoader.GetJoint(joint);

            GameObject gameObject = shape.Instantiate(parent.transform);
            
            JointScript jointScript = gameObject.AddComponent<JointScript>();
            jointScript.shape = shape;
            jointScript.SourceJoint = joint;

            jointScript.Id = joint.Id;
            jointScript.Controller = joint.Controller;

            jointScript.SetColor(joint.Color);

            if (!GameController.Instance.potatoMode)
                shape.ApplyTextures(gameObject);

            jointScript.SetBlueprintPosition(joint.PosA);
            jointScript.SetBlueprintRotation(joint.XaxisA, joint.ZaxisA);

            jointScript.DoRotationPositionOffset(joint.XaxisA, joint.ZaxisA); // required for joints

            return jointScript;
        }

        /// <summary>
        /// create child - joint references so both know what they are connected to
        /// </summary>
        /// <param name="blueprintScript"></param>
        /// <param name="blueprintData"></param>
        private void ArrangeJointReferencesUsingData(BlueprintScript blueprintScript, BlueprintData blueprintData)
        {
            // child -> joint is a bit of a pain because scriptchild knows nothing of joints[]
            int childIndex = 0;
            IEnumerable<Child> flatDataChildList = blueprintData.Bodies.SelectMany(body => body.Childs).Select(child => child);
            List<ChildScript> flatLiveChildList = blueprintScript.Bodies.SelectMany(body => body.Childs).Select(child => child).ToList();

            IEnumerable<Joint> flatDataJointList = blueprintData.Joints;
            List<JointScript> flatLiveJointsList = blueprintScript.Joints;

            if (blueprintData.Joints == null || blueprintData.Joints.Count == 0)
            {
                Debug.Log($"no joints found, skipping reference step");
                return;
            }

            foreach (Child childData in flatDataChildList)
            {
                if (childData.Joints?.Count > 0)
                {
                    ChildScript childScript = flatLiveChildList[childIndex];
                    childScript.connectedJoints = new List<JointScript>();
                    foreach(JointReference jointRef in childData.Joints)
                    {
                        JointScript jointScript = flatLiveJointsList.FirstOrDefault(joint => joint.Id == jointRef.Id);
                        if (jointScript == default)
                        {
                            Debug.LogWarning($"child.joints: reference to missing joint!");
                            continue;
                        }

                        childScript.connectedJoints.Add(jointScript);

                        // connect that joint to this child if it has the data to connect to this child:
                        Joint jointData = flatDataJointList.FirstOrDefault(joint => joint.Id == jointRef.Id);
                        if (jointData.ChildA == childScript.shapeIdx)
                        {
                            jointScript.childA = childScript;
                        }
                        if (jointData.ChildB == childScript.shapeIdx)
                        {
                            jointScript.childB = childScript;
                        }
                    }
                }
                childIndex++;
            }

            //Debug.Log($"Verifying joint-child connection references");
            // verify connections, perspective: joint
            int jointIndex = 0;
            foreach (Joint jointData in flatDataJointList)
            {
                JointScript jointScript = flatLiveJointsList[jointIndex];

                if (jointData.ChildA < 0 || jointData.ChildA >= flatLiveChildList.Count)
                {
                    if (jointScript.childA == null)
                    {
                        Debug.LogError($"Invalid Joints! no joint.childA information. Attempting fix");

                        // todo: attempt fix: find child(s) that is connected to this jointscript, 1 child: childA, 2 childs: check childB || error
                    }
                    else
                    {
                        Debug.LogWarning($"joint.childA had invalid information! resolved via child.joints!");
                    }
                }
                else
                {
                    ChildScript childScriptA = flatLiveChildList[jointData.ChildA];
                    jointScript.childA = childScriptA;
                    if (childScriptA.connectedJoints == null)
                        childScriptA.connectedJoints = new List<JointScript>();

                    if (!childScriptA.connectedJoints.Contains(jointScript))
                    {
                        Debug.LogWarning($"child.joints had missing information. resolving with joint.childA info!");
                        childScriptA.connectedJoints.Add(jointScript);
                    }
                }

                if (jointData.ChildB < 0 || jointData.ChildB >= flatLiveChildList.Count)
                {
                    if (jointScript.childB == null)
                    {
                        // this is allowed. a joint doesn't have to have a childB
                        // todo: attempt fix: find child(s) that is connected to this jointscript, 1 child: childA, 2 childs: check childB || ok
                    }
                    else
                    {
                        Debug.LogWarning($"joint.childB had invalid information! resolved via child.joints!"); // 'recovered' in prev step
                    }
                }
                else
                {
                    ChildScript childScriptB = flatLiveChildList[jointData.ChildB];
                    jointScript.childB = childScriptB;
                    if (childScriptB.connectedJoints == null)
                        childScriptB.connectedJoints = new List<JointScript>();

                    if (!childScriptB.connectedJoints.Contains(jointScript))
                    {
                        Debug.LogWarning($"child.joints had missing information. resolving with joint.childA info!");
                        childScriptB.connectedJoints.Add(jointScript);
                    }
                }
                jointIndex++;
            }

            // todo: to be complete there should be another verify run on all childs to check if connected joints actually reference them back.
            
        }

    }
}
