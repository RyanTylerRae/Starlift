#nullable enable

using UnityEngine;

/// <summary>
/// Plays a list of StoryFrames one after another through its own camera, drawn over the player's view, fading
/// between them with the player's ScreenFader. Ends on black, so whatever plays next fades in from there.
/// </summary>
public class StoryFrameSequence : MonoBehaviour
{
    public Camera? storyCamera;
    public StoryFrame[] frames = System.Array.Empty<StoryFrame>();

    private ScreenFader? screenFader;
    private int currentFrameIndex = -1;
    private float frameTime = 0f;
    private bool isPlaying = false;
    private bool isFinished = false;
    private float shakeTimer = 0f;
    private Vector3 shakeOffset = Vector3.zero;

    private Color levelAmbientLight = Color.black;
    private Color levelFogColor = Color.black;
    private float levelFogDensity = 0f;

    public bool IsPlaying { get { return isPlaying; } }

    public bool IsFinished { get { return isFinished; } }

    public void Play(ScreenFader fader)
    {
        screenFader = fader;
        isPlaying = true;
        isFinished = false;
        levelAmbientLight = RenderSettings.ambientLight;
        levelFogColor = RenderSettings.fogColor;
        levelFogDensity = RenderSettings.fogDensity;

        foreach (StoryFrame frame in frames)
        {
            frame.gameObject.SetActive(false);
        }

        if (storyCamera != null)
        {
            storyCamera.enabled = true;
        }

        currentFrameIndex = -1;
        ShowNextFrame();
    }

    // cuts straight to the black that the sequence would have ended on
    public void Skip()
    {
        if (!isPlaying)
        {
            return;
        }

        if (currentFrameIndex >= 0)
        {
            frames[currentFrameIndex].gameObject.SetActive(false);
        }

        Finish();
    }

    private void Update()
    {
        if (!isPlaying)
        {
            return;
        }

        frameTime += Time.deltaTime;
        if (frameTime >= frames[currentFrameIndex].duration)
        {
            ShowNextFrame();
            return;
        }

        ApplyFrame(frames[currentFrameIndex]);
    }

    private void ShowNextFrame()
    {
        if (currentFrameIndex >= 0)
        {
            frames[currentFrameIndex].gameObject.SetActive(false);
        }

        currentFrameIndex++;
        if (currentFrameIndex >= frames.Length)
        {
            Finish();
            return;
        }

        StoryFrame frame = frames[currentFrameIndex];
        frameTime = 0f;
        shakeTimer = 0f;
        shakeOffset = Vector3.zero;

        frame.gameObject.SetActive(true);
        ApplyAtmosphere(frame);
        frame.onShown.Invoke();
        ApplyFrame(frame);
    }

    private void Finish()
    {
        isPlaying = false;
        isFinished = true;
        SetAtmosphere(levelAmbientLight, levelFogColor, levelFogDensity);
        screenFader?.SetOpacity(1f);

        if (storyCamera != null)
        {
            storyCamera.enabled = false;
        }
    }

    private void ApplyFrame(StoryFrame frame)
    {
        ApplyFade(frame);

        if (storyCamera == null || frame.cameraStart == null || frame.cameraEnd == null)
        {
            return;
        }

        float progress = frame.duration > 0f ? Mathf.Clamp01(frameTime / frame.duration) : 1f;
        if (frame.easeCameraMove)
        {
            progress = Mathf.SmoothStep(0f, 1f, progress);
        }

        Vector3 position = Vector3.Lerp(frame.cameraStart.position, frame.cameraEnd.position, progress);
        Quaternion rotation = Quaternion.Slerp(frame.cameraStart.rotation, frame.cameraEnd.rotation, progress);
        Quaternion offset = Quaternion.Euler(GetSway(frame) + GetShake(frame));

        storyCamera.fieldOfView = frame.fieldOfView;
        storyCamera.transform.SetPositionAndRotation(position, rotation * offset);
    }

    private void ApplyAtmosphere(StoryFrame frame)
    {
        if (!frame.overrideAtmosphere)
        {
            SetAtmosphere(levelAmbientLight, levelFogColor, levelFogDensity);
            return;
        }

        SetAtmosphere(frame.ambientLight, frame.fogColor, frame.fogDensity);
    }

    private void SetAtmosphere(Color ambientLight, Color fogColor, float fogDensity)
    {
        RenderSettings.ambientLight = ambientLight;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = fogDensity;

        if (storyCamera != null)
        {
            storyCamera.backgroundColor = fogColor;
        }
    }

    private void ApplyFade(StoryFrame frame)
    {
        float fadeIn = frame.fadeInDuration > 0f ? 1f - frameTime / frame.fadeInDuration : 0f;
        float timeLeft = frame.duration - frameTime;
        float fadeOut = frame.fadeOutDuration > 0f ? 1f - timeLeft / frame.fadeOutDuration : 0f;
        screenFader?.SetOpacity(Mathf.Clamp01(Mathf.Max(fadeIn, fadeOut)));
    }

    // each axis runs at its own rate, so the sway doesn't visibly repeat
    private Vector3 GetSway(StoryFrame frame)
    {
        if (frame.swayPeriod <= 0f)
        {
            return Vector3.zero;
        }

        float angle = frameTime / frame.swayPeriod * Mathf.PI * 2f;
        Vector3 wave = new Vector3(Mathf.Sin(angle), Mathf.Sin(angle * 0.5f), Mathf.Sin(angle * 0.5f + 1f));
        return Vector3.Scale(wave, frame.swayAngles);
    }

    private Vector3 GetShake(StoryFrame frame)
    {
        if (frameTime >= frame.shakeDuration)
        {
            return Vector3.zero;
        }

        shakeTimer -= Time.deltaTime;
        if (shakeTimer <= 0f)
        {
            shakeTimer = frame.shakeUpdateInterval;
            shakeOffset = Vector3.Scale(Random.insideUnitSphere, frame.shakeAngles);
        }

        return shakeOffset * (1f - frameTime / frame.shakeDuration);
    }
}
