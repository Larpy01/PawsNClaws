(() => {
    const species = document.getElementById("Species");
    const breed = document.getElementById("Breed");
    const groups = new Map([...breed.querySelectorAll("[data-species]")]
        .map(group => [group.dataset.species.toLowerCase(), group]));
    const recordedBreed = breed.querySelector("[data-recorded-breed]");
    const originalSpecies = species.value;

    function filterBreeds(value) {
        for (const group of groups.values()) group.remove();
        recordedBreed?.remove();

        const matchingGroup = groups.get(species.value.toLowerCase());
        if (matchingGroup) breed.append(matchingGroup);
        if (recordedBreed && species.value === originalSpecies) breed.append(recordedBreed);

        breed.value = value;
        if (breed.selectedIndex < 0) breed.value = "";
    }

    species.addEventListener("change", () => filterBreeds(""));
    filterBreeds(breed.value);
})();
