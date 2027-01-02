#nullable enable

using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

public class ScreenFader : MonoBehaviour
{
    public Image? fadeImage;

    // a fade gives up once anything newer sets the opacity, so two never fight over it
    private int fadeId = 0;

    public void SetOpacity(float opacity)
    {
        fadeId++;

        if (fadeImage == null)
        {
            Debug.LogError("ScreenFader: Fade Image is not assigned!");
            return;
        }

        Color newColor = fadeImage.color;
        newColor.a = opacity;
        fadeImage.color = newColor;
    }

    public async Task FadeToOpacity(float targetOpacity, float duration)
    {
        if (fadeImage == null)
        {
            Debug.LogError("ScreenFader: Fade Image is not assigned!");
            return;
        }

        int currentFadeId = ++fadeId;
        targetOpacity = Mathf.Clamp01(targetOpacity);

        if (duration > 0.0f)
        {
            Color startColor = fadeImage.color;
            float startOpacity = startColor.a;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                t = t * t;  // easing to feel better

                Color newColor = startColor;
                newColor.a = Mathf.Lerp(startOpacity, targetOpacity, t);
                fadeImage.color = newColor;

                await Task.Yield();

                // the image may be destroyed mid-fade (e.g. scene unload)
                if (fadeImage == null || currentFadeId != fadeId)
                {
                    return;
                }
            }
        }

        Color finalColor = fadeImage.color;
        finalColor.a = targetOpacity;
        fadeImage.color = finalColor;
    }
}
