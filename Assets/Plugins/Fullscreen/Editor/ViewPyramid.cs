using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityObject = UnityEngine.Object;
using HostView = UnityEngine.ScriptableObject;
using View = UnityEngine.ScriptableObject;
using ContainerWindow = UnityEngine.ScriptableObject;
#if UNITY_6000_6_OR_NEWER
using WindowId = UnityEngine.EntityId;
#else
using WindowId = System.Int32;
#endif

namespace FullscreenEditor {
    /// <summary>Represents the pyramid containing all the elements that make up a window.</summary>
    [Serializable]
    public struct ViewPyramid {

        /// <summary>The actual window, may be null if the pyramid was created from a view or container.</summary>
        public EditorWindow Window {
            get {
                if (!m_window)
                    m_window = (EditorWindow)ResolveObject(m_windowInstanceID);
                return m_window;
            }
            set {
                m_window = value;
                m_windowInstanceID = GetObjectId(m_window);
            }
        }

        /// <summary>View that controls how the window (and child view) are drawn.</summary>
        public View View {
            get {
                if (!m_view)
                    m_view = (View)ResolveObject(m_viewInstanceID);
                return m_view;
            }
            set {
                value.EnsureOfType(Types.View);
                m_view = value;
                m_viewInstanceID = GetObjectId(m_view);
            }
        }

        /// <summary>The native window.</summary>
        public ContainerWindow Container {
            get {
                if (!m_container)
                    m_container = (ContainerWindow)ResolveObject(m_containerInstanceID);
                return m_container;
            }
            set {
                value.EnsureOfType(Types.ContainerWindow);
                m_container = value;
                m_containerInstanceID = GetObjectId(m_container);
            }
        }

        [SerializeField] private EditorWindow m_window;
        [SerializeField] private View m_view;
        [SerializeField] private ContainerWindow m_container;

        [SerializeField] private WindowId m_windowInstanceID;
        [SerializeField] private WindowId m_viewInstanceID;
        [SerializeField] private WindowId m_containerInstanceID;

        /// <summary>Create a new instance and automatically assigns the window, view and container.</summary>
        public ViewPyramid(ScriptableObject viewOrWindow) {

            if (!viewOrWindow) {
                m_window = null;
                m_view = null;
                m_container = null;
            } else if (viewOrWindow.IsOfType(typeof(EditorWindow))) {
                m_window = viewOrWindow as EditorWindow;
                m_view = m_window.GetFieldValue<View>("m_Parent");
                m_container = m_view.GetPropertyValue<ContainerWindow>("window");
            } else if (viewOrWindow.IsOfType(Types.View)) {
                m_window = null;
                m_view = viewOrWindow;
                m_container = m_view.GetPropertyValue<ContainerWindow>("window");
            } else if (viewOrWindow.IsOfType(Types.ContainerWindow)) {
                m_window = null;
                m_view = viewOrWindow.GetPropertyValue<ContainerWindow>("rootView");
                m_container = viewOrWindow;
            } else {
                throw new ArgumentException("Param must be of type EditorWindow, View or ContainerWindow", "viewOrWindow");
            }

            if (!m_window && m_view && m_view.IsOfType(Types.HostView))
                m_window = m_view.GetPropertyValue<EditorWindow>("actualView");

            m_windowInstanceID = GetObjectId(m_window);
            m_viewInstanceID = GetObjectId(m_view);
            m_containerInstanceID = GetObjectId(m_container);

        }

        private static WindowId GetObjectId(UnityObject value) {
#if UNITY_6000_6_OR_NEWER
            return value ? value.GetEntityId() : EntityId.None;
#else
            return value ? value.GetInstanceID() : 0;
#endif
        }

        private static UnityObject ResolveObject(WindowId id) {
#if UNITY_6000_6_OR_NEWER
            return id.IsValid() ? EditorUtility.EntityIdToObject(id) : null;
#else
            return id != 0 ? EditorUtility.InstanceIDToObject(id) : null;
#endif
        }

    }
}
