namespace PawsNClaws.Local.Models;

public sealed record WorkspaceSettings(string Name, string? Email, IReadOnlyList<string> Roles, bool IsTechnical);
