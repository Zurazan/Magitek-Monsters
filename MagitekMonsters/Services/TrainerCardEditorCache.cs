using System;
using System.Collections.Generic;
using System.Linq;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public sealed class TrainerCardEditorCache
{
    private TrainerSnapshotDto? owner;
    private TrainerCardPreferences? draft;
    private IReadOnlyList<RegionalLeagueDto>? regions;
    private HabitatJournal? journal;
    private IReadOnlyList<PokemonDto>? party, storage;
    private readonly List<string> awards = [];
    private TrainerCardView? view;
    private TrainerProfileDto? profile;
    private string? query;
    private bool unlockedOnly;
    private IReadOnlyList<TrainerCardTitle>? filtered;

    public (TrainerCardView View, TrainerProfileDto Profile) Read(TrainerSnapshotDto trainer, TrainerCardPreferences preferences,
        IReadOnlyList<RegionalLeagueDto> leagues)
    {
        if (view is not null && profile is not null && ReferenceEquals(owner, trainer)
            && ReferenceEquals(regions, leagues) && ReferenceEquals(journal, trainer.Pokedex.Journal)
            && ReferenceEquals(party, trainer.Party) && ReferenceEquals(storage, trainer.Storage)
            && profile.VanityCode == trainer.User.VanityCode && awards.SequenceEqual(trainer.TitleIds)
            && TrainerCard.Same(draft, preferences)) return (view, profile);

        owner = trainer;
        regions = leagues;
        party = trainer.Party;
        storage = trainer.Storage;
        journal = trainer.Pokedex.Journal;
        awards.Clear();
        awards.AddRange(trainer.TitleIds);
        draft = preferences.Copy();
        view = TrainerCard.Resolve(trainer, preferences, leagues);
        profile = TrainerCard.Profile(trainer, view);
        filtered = null;
        return (view, profile);
    }

    public IReadOnlyList<TrainerCardTitle> Titles(string search, bool unlocked)
    {
        if (view is null) return [];
        if (search.Length == 0 && !unlocked) return view.Titles;
        if (filtered is not null && query == search && unlockedOnly == unlocked) return filtered;
        query = search;
        unlockedOnly = unlocked;
        var matches = new List<TrainerCardTitle>();
        foreach (var title in view.Titles)
            if ((!unlocked || title.Unlocked) && title.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                matches.Add(title);
        return filtered = matches;
    }
}
