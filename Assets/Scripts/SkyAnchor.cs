#nullable enable

using UnityEngine;

/// <summary>
/// Keeps sky objects (planets, moons) infinitely far away: follows the player's camera position, never its
/// rotation, so flying across the level doesn't bring them any closer. Place it at the viewpoint the sky was
/// composed from, with the planets as children.
/// </summary>
public class SkyAnchor : MonoBehaviour
{
    private Camera? playerCamera;

    private void LateUpdate()
    {
        if (playerCamera == null)
        {
            playerCamera = StarliftStatics.FindFirstPersonController()?.playerCamera;
        }

        if (playerCamera == null)
        {
            return;
        }

        transform.position = playerCamera.transform.position;
    }
}
