using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    [CreateAssetMenu(fileName = "UiIconRegistry", menuName = "Athanasia/UI Icon Registry")]
    public class UiIconRegistrySO : ScriptableObject
    {
        [System.Serializable]
        public struct Entry
        {
            public string Key;
            public VectorImage Icon;
        }

        public List<Entry> Entries = new List<Entry>();

        public void RegisterAll()
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (!string.IsNullOrEmpty(Entries[i].Key) && Entries[i].Icon != null)
                {
                    UiIconHelper.RegisterIcon(Entries[i].Key, Entries[i].Icon);
                }
            }
        }
    }
}
