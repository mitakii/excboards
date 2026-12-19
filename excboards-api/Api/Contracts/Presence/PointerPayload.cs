namespace excboards_api.Contracts.Presence;

// Mirrors Excalidraw's collaborator pointer state; relayed, never persisted
public record PointerPayload(double X, double Y, string Tool, string Button, List<string>? SelectedElementIds);
