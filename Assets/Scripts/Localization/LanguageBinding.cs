using System;
using UnityEngine;

namespace Assets.Scripts.Localization
{
    internal sealed class LanguageBinding : MonoBehaviour
    {
        private Action refresh;

        public void Set(Action apply)
        {
            refresh = apply;
            Refresh();
        }

        private void OnEnable()
        {
            EditorLanguage.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => EditorLanguage.Changed -= Refresh;

        private void Refresh() => refresh?.Invoke();
    }
}
