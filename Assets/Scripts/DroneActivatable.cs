#nullable enable

using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// An object the companion drone powers up. Interacting with it up close sends the drone over; it activates when
/// the drone arrives and starts inspecting it: it turns activatedColor and onActivated fires once.
/// Requests aren't queued. If the drone is sent somewhere else (or gives up) first, this is forgotten and has to
/// be interacted with again. Can't be used while disabled.
/// InteractSystem finds it by its collider, so the collider has to be on this same object.
/// </summary>
[RequireComponent(typeof(HoverTooltip))]
public class DroneActivatable : Interactable
{
    public override ETooltipActionType ActionType
    {
        get { return ETooltipActionType.Use; }
    }

    public Color activatedColor = new Color(0.2f, 1f, 0.35f);
    public string colorProperty = "_BaseColor";

    // fires once, when the drone arrives
    public UnityEvent onActivated = new();

    private DroneController? drone;
    private bool isActivated = false;

    public bool IsActivated { get { return isActivated; } }

    protected override bool HandleCanInteract()
    {
        return isActiveAndEnabled && !isActivated && drone != null && drone.isActiveAndEnabled && !IsDroneTarget();
    }

    protected override void HandleInteract()
    {
        if (drone != null)
        {
            drone.SetInspectTarget(transform);
        }
    }

    private void Update()
    {
        if (isActivated)
        {
            return;
        }

        if (drone == null)
        {
            drone = StarliftStatics.FindDrone();
        }

        if (drone != null && IsDroneTarget() && drone.IsAtInspectTarget)
        {
            Activate();
        }
    }

    private bool IsDroneTarget()
    {
        return drone != null && drone.isActiveAndEnabled && drone.InspectTarget == transform && drone.IsBusyWithInspectTarget;
    }

    private void Activate()
    {
        isActivated = true;

        MaterialPropertyBlock block = new();
        foreach (Renderer meshRenderer in GetComponentsInChildren<Renderer>())
        {
            meshRenderer.GetPropertyBlock(block);
            block.SetColor(colorProperty, activatedColor);
            meshRenderer.SetPropertyBlock(block);
        }

        onActivated.Invoke();
    }
}
