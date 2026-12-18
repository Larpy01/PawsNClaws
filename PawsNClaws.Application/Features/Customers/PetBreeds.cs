namespace PawsNClaws.Application.Features.Customers;

public static class PetBreeds
{
    public const string Other = "Other / mixed";

    public static bool IsChoice(string? species, string? breed) =>
        string.IsNullOrEmpty(breed) || breed == Other ||
        (BreedsBySpecies.TryGetValue(species ?? "", out var choices) && choices.Contains(breed));

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> BreedsBySpecies { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Cat"] = ["Bengal", "British Shorthair", "Domestic Longhair", "Domestic Shorthair", "Maine Coon", "Mixed breed", "Persian", "Puspin", "Ragdoll", "Russian Blue", "Scottish Fold", "Siamese", "Sphynx"],
            ["Dog"] = ["Aspin", "Beagle", "Belgian Malinois", "Chihuahua", "Chow Chow", "Dachshund", "French Bulldog", "German Shepherd", "Golden Retriever", "Labrador Retriever", "Maltese", "Mixed breed", "Pomeranian", "Poodle", "Pug", "Shih Tzu", "Siberian Husky", "Welsh Corgi", "Yorkshire Terrier"]
        };
}
