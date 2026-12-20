/// Adds continuous interaction and a stop event for actions such as repairing a barrier.
/// NewPlayerInteraction calls these methods while a valid target stays under the crosshair and when the
/// hold ends.

public interface IHoldInteractable : IInteractable
{
    // Use deltaTime to advance progress independently of frame rate.
    void HoldInteract(NewPlayerInteraction playerInteraction, float deltaTime);
    // Clear any pending progress when the player stops interacting.
    void StopHoldInteract(NewPlayerInteraction playerInteraction);
}