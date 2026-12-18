namespace PawsNClaws.Local.Models;

public static class PetOptions
{
    public static IReadOnlyList<string> Sizes { get; } =
        ["Extra small", "Small", "Medium", "Large", "Extra large", "Giant"];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> BreedsBySpecies =>
        PawsNClaws.Application.Features.Customers.PetBreeds.BreedsBySpecies;
}
