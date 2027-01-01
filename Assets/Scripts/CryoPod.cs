#nullable enable

using TMPro;
using UnityEngine;

/// <summary>
/// The pod the player wakes up in: frost over the glass, a status line on the inside of the door, and a door that
/// can be blown off. Driven by SM_CryoIntro.
/// </summary>
public class CryoPod : MonoBehaviour
{
    [Header("Frost")]
    // creeps in from the rim first, then the second layer closes over the middle
    public SpriteRenderer? frostRim;
    public SpriteRenderer? frostFull;

    [Header("Status line")]
    public TMP_Text? statusText;
    public float statusBlinkSeconds = 0.9f;
    // fraction of each blink the text is lit
    [Range(0f, 1f)]
    public float statusLitFraction = 0.65f;

    [Header("Door")]
    // moves along this transform's forward when it's released
    public Rigidbody? door;
    public float doorSpeed = 7f;
    public Vector3 doorSpin = new Vector3(0.9f, 0.35f, 0.5f);
    public ParticleSystem? releaseBurst;

    // off while the player is held inside, since turning to look would push their body into the walls
    public Collider[] shellColliders = System.Array.Empty<Collider>();

    private bool isStatusBlinking = false;
    private float statusTimer = 0f;

    public Vector3 ReleaseDirection { get { return transform.forward; } }

    private void Update()
    {
        if (statusText == null || !isStatusBlinking || statusBlinkSeconds <= 0f)
        {
            return;
        }

        statusTimer += Time.deltaTime;
        statusText.enabled = Mathf.Repeat(statusTimer / statusBlinkSeconds, 1f) < statusLitFraction;
    }

    public void SetFrost(float amount)
    {
        SetOpacity(frostRim, Mathf.InverseLerp(0f, 0.6f, amount));
        SetOpacity(frostFull, Mathf.InverseLerp(0.35f, 1f, amount));
    }

    public void ShowStatus(string key, Color color, bool blink)
    {
        if (statusText == null)
        {
            return;
        }

        statusText.text = LocalizationManager.Instance?.GetTranslation(key) ?? key;
        statusText.color = color;
        statusText.enabled = true;
        isStatusBlinking = blink;
        statusTimer = 0f;
    }

    public void ClearStatus()
    {
        isStatusBlinking = false;
        if (statusText != null)
        {
            statusText.enabled = false;
        }
    }

    public void SetShellSolid(bool isSolid)
    {
        foreach (Collider shellCollider in shellColliders)
        {
            shellCollider.enabled = isSolid;
        }
    }

    public void BlowDoor()
    {
        ClearStatus();
        SetFrost(0f);
        releaseBurst?.Play();

        if (door != null)
        {
            door.isKinematic = false;
            door.linearVelocity = ReleaseDirection * doorSpeed;
            door.angularVelocity = transform.TransformDirection(doorSpin);
        }
    }

    private static void SetOpacity(SpriteRenderer? sprite, float opacity)
    {
        if (sprite == null)
        {
            return;
        }

        Color color = sprite.color;
        color.a = opacity;
        sprite.color = color;
    }
}
