#nullable enable

using System;
using UnityEngine;

/// <summary>
/// The settings screen's sections (gameplay, graphics, audio, input). Each section button calls SelectSection
/// with its index, which shows that section's panel and the marker next to its button.
/// </summary>
public class SettingsMenu : MonoBehaviour
{
    [Serializable]
    public class Section
    {
        public GameObject? panel;
        public GameObject? selectedMarker;
    }

    public Section[] sections = Array.Empty<Section>();

    private void OnEnable()
    {
        SelectSection(0);
    }

    public void SelectSection(int index)
    {
        for (int i = 0; i < sections.Length; i++)
        {
            bool isSelected = i == index;
            SetActive(sections[i].panel, isSelected);
            SetActive(sections[i].selectedMarker, isSelected);
        }
    }

    private static void SetActive(GameObject? target, bool isActive)
    {
        if (target != null)
        {
            target.SetActive(isActive);
        }
    }
}
