#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Points the player at what a DirectedSequence is showing: when the sequence starts, the view turns roughly
/// toward lookTarget, then the player can look around inside a small cone until it's released. Also plays camera
/// shakes at set times. Movement is left alone, so it works in the middle of a jump.
/// </summary>
[RequireComponent(typeof(DirectedSequence))]
public class SequenceLookFocus : MonoBehaviour
{
    [Serializable]
    public class CameraShake
    {
        public float startTime = 0.0f;
        public float duration = 1.0f;
        public Vector3 positionHalfExtents = new Vector3(0.2f, 0.2f, 0.0f);

        // degrees - out in open space nothing is close enough for the position offset alone to show
        public Vector3 rotationHalfExtents = new Vector3(0.5f, 0.5f, 0.5f);

        // seconds between picking new offsets
        public float updateInterval = 0.04f;
    }

    public Transform? lookTarget;
    public float turnDuration = 1.0f;
    public float lookConeHalfAngle = 15.0f;

    // seconds into the sequence that the player gets their view and HUD back, while the sequence plays on
    // behind them - 0 waits for the sequence to end
    public float releaseTime = 0.0f;

    public List<CameraShake> shakes = new();

    private DirectedSequence? sequence;
    private FirstPersonController? playerController;
    private Entity? playerEntity;
    private bool wasPlaying = false;
    private bool isHoldingLook = false;
    private bool isConeSet = false;
    private bool hasPlayerDied = false;
    private float elapsed = 0.0f;

    public void Start()
    {
        sequence = GetComponent<DirectedSequence>();
    }

    public void OnDisable()
    {
        Release();
    }

    public void Update()
    {
        if (sequence == null)
        {
            return;
        }

        if (!sequence.IsPlaying)
        {
            Release();
            wasPlaying = false;
            return;
        }

        float previousElapsed = elapsed;
        elapsed += Time.deltaTime;

        if (!wasPlaying)
        {
            Begin();

            // below zero so a shake at time 0 still counts as newly reached
            previousElapsed = -1.0f;
        }

        if (playerEntity != null && !playerEntity.IsAlive)
        {
            hasPlayerDied = true;
            Release();
        }

        if (hasPlayerDied)
        {
            return;
        }

        if (isHoldingLook && !isConeSet && playerController != null && !playerController.IsTurningLook)
        {
            playerController.SetLookCone(lookConeHalfAngle, lookConeHalfAngle);
            isConeSet = true;
        }

        foreach (CameraShake shake in shakes)
        {
            if (shake.startTime > previousElapsed && shake.startTime <= elapsed)
            {
                playerController?.TriggerCameraShake(shake.duration, shake.positionHalfExtents, shake.rotationHalfExtents, shake.updateInterval);
            }
        }

        if (releaseTime > 0.0f && elapsed >= releaseTime)
        {
            Release();
        }
    }

    private void Begin()
    {
        wasPlaying = true;
        hasPlayerDied = false;
        isConeSet = false;
        elapsed = 0.0f;

        playerController = StarliftStatics.FindFirstPersonController();
        if (playerController == null)
        {
            return;
        }

        playerEntity = playerController.GetComponent<Entity>();

        if (lookTarget != null)
        {
            playerController.TurnLookToward(lookTarget.position, turnDuration);
            isHoldingLook = true;
        }
    }

    private void Release()
    {
        if (sequence != null && wasPlaying)
        {
            CinematicBars.Instance?.Hide(sequence);
        }

        if (!isHoldingLook)
        {
            return;
        }

        isHoldingLook = false;

        if (playerController != null)
        {
            playerController.ClearLookCone();
        }
    }
}
