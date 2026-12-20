/// Defines how a target shows its prompt and responds to player interaction.
/// NewPlayerInteraction checks the target every frame and sends a queued press to the active target.

using TMPro;

public interface IInteractable
{
    // Set the prompt text and return whether the player can use this target.
    public bool CanInteract(TextMeshProUGUI interactText, NewPlayerInteraction playerInteraction);
    // Attempt the action and report whether it succeeded.
    public bool Interact(NewPlayerInteraction playerInteraction);
}