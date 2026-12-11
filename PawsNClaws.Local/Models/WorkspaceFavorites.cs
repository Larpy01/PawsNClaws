namespace PawsNClaws.Local.Models;

public sealed record WorkspaceFavorite(string Label, string Href, string Icon, bool Current);

public sealed record WorkspaceFavorites(string Scope, WorkspaceFavorite[] Choices);
