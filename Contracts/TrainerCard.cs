using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public sealed class TrainerCardPreferences
{
    public string FeaturedPokemonId { get; set; } = string.Empty;
    public string TitleId { get; set; } = "trainer";
    public int Color { get; set; }
    public List<string>? BadgeIds { get; set; }
    public bool Shared { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BackgroundId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FoilId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SendOutEffectId { get; set; }

    public TrainerCardPreferences Copy() => new() { FeaturedPokemonId = FeaturedPokemonId, TitleId = TitleId,
        Color = Color, BadgeIds = BadgeIds?.ToList(), Shared = Shared, BackgroundId = BackgroundId, FoilId = FoilId, SendOutEffectId = SendOutEffectId };
}

public sealed record TrainerCardTitle(string Id, string Name, string Requirement, bool Unlocked);
public sealed record TrainerCardBadge(string Id, string Name, string Detail, string Mark);
public sealed record TrainerCardAwardCosmetic(string Id, string Name, string Category, string TitleId);
public sealed record TrainerCardView(PokemonDto? Partner, TrainerCardTitle Title, int Color,
    IReadOnlyList<TrainerCardBadge> Badges, IReadOnlyList<TrainerCardBadge> EarnedBadges, string? BackgroundId = null, string? FoilId = null)
{
    [JsonIgnore] public IReadOnlyList<TrainerCardTitle> Titles { get; init; } = [];
}

public static class TrainerCard
{
    public const int MaximumBadges = 3;
    public const string BackgroundCategory = "card-background";
    public const string FoilCategory = "card-foil";
    public const string SendOutCategory = "send-out-effect";
    public const string EventHorizon = "card-background-event-horizon";
    public const string BlackChrome = "card-foil-gravitational-lensing";
    public const string Daybreak = "card-background-alpha-horizon";
    public const string BurnishedGold = "card-foil-first-light";
    public const string Moonrise = "card-background-beta-beacon";
    public const string MoonlightReflection = "card-foil-signal-crest";
    public static bool IsCosmetic(string category) => category is BackgroundCategory or FoilCategory or SendOutCategory;
    public static IReadOnlyList<TrainerCardAwardCosmetic> AwardCosmetics { get; } = Array.AsReadOnly<TrainerCardAwardCosmetic>(
        [
            new(EventHorizon, "Event Horizon", BackgroundCategory, "developer"),
            new(BlackChrome, "Black Chrome", FoilCategory, "developer"),
            new(Daybreak, "Daybreak", BackgroundCategory, "alpha-tester"),
            new(BurnishedGold, "Burnished Gold", FoilCategory, "alpha-tester"),
            new(Moonrise, "Moonrise", BackgroundCategory, "beta-tester"),
            new(MoonlightReflection, "Moonlight Reflection", FoilCategory, "beta-tester"),
            new("send-out-effect-event-horizon", "Event Horizon", SendOutCategory, "developer"),
            new("send-out-effect-solar-flare", "Solar Flare", SendOutCategory, "alpha-tester"),
            new("send-out-effect-lunar-halo", "Lunar Halo", SendOutCategory, "beta-tester")
        ]);
    public static IReadOnlyList<string> ColorNames { get; } = Array.AsReadOnly<string>(
        ["Blue", "Red", "Green", "Gold", "Purple", "Pink", "Teal", "Orange", "Silver", "Cyan", "Lavender", "Rose"]);
    public static IReadOnlyList<(string Id, string Name, string Requirement)> SpecialTitles { get; } =
        Array.AsReadOnly<(string, string, string)>(
        [
            ("developer", "Developer", "Awarded to the developer of Magitek Monsters."),
            ("alpha-tester", "Alpha Tester", "Joined Magitek Monsters during alpha testing."),
            ("beta-tester", "Beta Tester", "Chose a starter before the 1.0.0.0 release."),
            ("magitek-industries", "Magitek Industries", "Awarded by a Magitek Monsters admin."),
            ("lightless", "Lightless", "Awarded by a Magitek Monsters admin.")
        ]);

    public static string? ResolveCosmetic(string? id, string category, IReadOnlyCollection<string> titleIds)
    {
        var award = AwardCosmetics.FirstOrDefault(entry => entry.Id == id);
        return award is null || (award.Category == category && titleIds.Contains(award.TitleId, StringComparer.Ordinal)) ? id : "";
    }

    public static TrainerProfileDto Profile(TrainerSnapshotDto trainer, TrainerCardPreferences preferences, IReadOnlyList<RegionalLeagueDto>? regions = null)
    {
        return Profile(trainer, Resolve(trainer, preferences, regions));
    }

    public static TrainerProfileDto Profile(TrainerSnapshotDto trainer, TrainerCardView card)
    {
        return new() { TrainerId = trainer.User.TrainerId, VanityCode = trainer.User.VanityCode, DisplayName = trainer.User.VanityCode ?? trainer.User.TrainerId,
            TitleId = card.Title.Id, Title = card.Title.Name, Color = card.Color, Badges = card.Badges.ToList(),
            BackgroundId = card.BackgroundId, FoilId = card.FoilId,
            Partner = card.Partner is null ? null : new() { Species = card.Partner.Species, Form = card.Partner.Form,
                Nickname = card.Partner.Nickname, Level = card.Partner.Level, Shiny = card.Partner.Shiny, Gender = card.Partner.Gender },
            RegisteredSpecies = trainer.CollectionPoints.RegisteredSpecies, ShinySpecies = trainer.Pokedex.ShinyCaught,
            TrainerWins = trainer.PveProgress.TotalWins, FrontierWins = trainer.Frontier.LifetimeWins };
    }

    public static bool Same(TrainerCardPreferences? first, TrainerCardPreferences? second) => first is not null && second is not null
        && first.FeaturedPokemonId == second.FeaturedPokemonId && first.TitleId == second.TitleId && first.Color == second.Color
        && (first.BackgroundId ?? "") == (second.BackgroundId ?? "") && (first.FoilId ?? "") == (second.FoilId ?? "")
        && (first.SendOutEffectId ?? "") == (second.SendOutEffectId ?? "")
        && first.Shared == second.Shared && (first.BadgeIds is null ? second.BadgeIds is null
            : second.BadgeIds is not null && first.BadgeIds.SequenceEqual(second.BadgeIds, StringComparer.Ordinal));

    public static bool Valid(TrainerSnapshotDto trainer, TrainerCardPreferences preferences, IReadOnlyList<RegionalLeagueDto>? regions = null)
        => Valid(preferences, Resolve(trainer, preferences, regions), regions);

    public static bool Valid(TrainerCardPreferences preferences, TrainerCardView card, IReadOnlyList<RegionalLeagueDto>? regions)
    {
        var badges = preferences.BadgeIds?.Select(id => TrainerLeagueRecords.BadgeId(id, regions ?? [])).ToArray() ?? [];
        return preferences.Color >= 0 && preferences.Color < ColorNames.Count && card.Title.Id == preferences.TitleId
            && (preferences.FeaturedPokemonId.Length == 0 || card.Partner?.Id == preferences.FeaturedPokemonId)
            && (preferences.BadgeIds is null || preferences.BadgeIds.Count <= MaximumBadges
                && badges.Distinct(StringComparer.Ordinal).Count() == badges.Length
                && badges.All(id => card.EarnedBadges.Any(badge => badge.Id == id)));
    }

    public static TrainerCardPreferences Preferences(IDictionary<string, TrainerCardPreferences> cards, string trainerId)
    {
        if (!cards.TryGetValue(trainerId, out var preferences) || preferences is null)
            cards[trainerId] = preferences = new TrainerCardPreferences();
        preferences.FeaturedPokemonId ??= string.Empty;
        preferences.TitleId ??= "trainer";
        return preferences;
    }

    public static IReadOnlyList<TrainerCardBadge> Podium { get; } =
    [
        new("podium-gold", "Season Champion", "Finish first in a ranked season.", "1"),
        new("podium-silver", "Runner-up", "Finish second in a ranked season.", "2"),
        new("podium-bronze", "Third place", "Finish third in a ranked season.", "3")
    ];

    public static IReadOnlyList<TrainerCardTitle> Titles(TrainerSnapshotDto trainer, IReadOnlyList<RegionalLeagueDto>? regions = null)
        => BuildTitles(trainer, TrainerLeagueRecords.Resolve(trainer, regions ?? []));

    private static IReadOnlyList<TrainerCardTitle> BuildTitles(TrainerSnapshotDto trainer, IReadOnlyList<TrainerLeagueRecord> leagues)
    {
        var titles = new List<TrainerCardTitle>
        {
        new("trainer", "Pokémon Trainer", "Choose your first partner.", true),
        new("collector", "Pokémon Collector", "Register 50 different species.", trainer.CollectionPoints.RegisteredSpecies >= 50),
        new("researcher", "Pokédex Researcher", "Register 250 different species.", trainer.CollectionPoints.RegisteredSpecies >= 250),
        new("shiny", "Shiny Enthusiast", "Register a shiny species.", trainer.Pokedex.ShinyCaught > 0),
        new("ace", "Ace Trainer", "Win 25 trainer battles.", trainer.PveProgress.TotalWins >= 25),
        new("challenger", "Frontier Challenger", "Win 25 Frontier battles.", trainer.Frontier.LifetimeWins >= 25),
        new("veteran", "Frontier Veteran", "Reach a Standard Frontier streak of 21.", trainer.Frontier.BestStandard >= 21),
        new("badges", "Badge Collector", "Earn every Gym badge required by one regional League lineup.", leagues.Any(league => league.CompletedChallenge(badgesOnly: true))),
        new("island-challenger", "Island Challenger", "Complete an Alola lineup's trials and grand trials.", leagues.Any(league => league.Region.Format == "trials" && league.CompletedChallenge()))
        };
        titles.AddRange(trainer.Pokedex.Journal.Awards.Select(award =>
            new TrainerCardTitle(award.Id, award.Name, award.Requirement, award.Earned)));
        titles.Add(new("season-champion", "Season Champion", "Finish first in a ranked season.", trainer.TitleIds.Contains("podium-gold")));
        titles.AddRange(SpecialTitles.Select(title => new TrainerCardTitle(title.Id, title.Name, title.Requirement,
            trainer.TitleIds.Contains(title.Id, StringComparer.Ordinal))));
        titles.AddRange(leagues.Select(league => new TrainerCardTitle("champion:" + league.Region.Id,
            league.Region.Id == "blueberry" ? "Blueberry Champion" : league.Region.Name + " Champion",
            "Complete a full " + league.Region.Name + " League lineup. Exhibition battles do not count.", league.Champion)));
        titles.Add(new("league-master", "League Master", "Complete a full League lineup in every region, including Blueberry Academy.", leagues.Count > 0 && leagues.All(league => league.Champion)));
        return titles;
    }

    public static TrainerCardBadge? CommunityRibbon(string opponentId)
    {
        if (!opponentId.StartsWith("community-s", StringComparison.Ordinal) || !opponentId.EndsWith("-champion", StringComparison.Ordinal)) return null;
        var season = opponentId["community-s".Length..^"-champion".Length];
        if (season.Length == 0 || season[0] == '0' || !season.All(char.IsAsciiDigit)) return null;
        return new($"community:s{season}", $"Community League / Season {season}", $"Defeat the Season {season} Community League Champion.", "C");
    }

    public static PokemonDto? ResolvePartner(TrainerSnapshotDto trainer, string? id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            var featured = trainer.Party.FirstOrDefault(p => p.Id == id) ?? trainer.Storage.FirstOrDefault(p => p.Id == id);
            if (featured is not null) return featured;
        }
        return trainer.Party.OrderBy(p => p.PartySlot).FirstOrDefault() ?? trainer.Storage.FirstOrDefault();
    }

    public static TrainerCardView Resolve(TrainerSnapshotDto trainer, TrainerCardPreferences preferences, IReadOnlyList<RegionalLeagueDto>? regions = null)
    {
        var partner = ResolvePartner(trainer, preferences.FeaturedPokemonId);
        var leagues = TrainerLeagueRecords.Resolve(trainer, regions ?? []);
        var titles = BuildTitles(trainer, leagues);
        var title = titles.FirstOrDefault(entry => entry.Id == preferences.TitleId && entry.Unlocked) ?? titles[0];
        var earned = new List<TrainerCardBadge>();
        foreach (var league in leagues)
        {
            if (league.Champion) earned.Add(new("champion:" + league.Region.Id, league.Region.Name + " Champion", "Completed a full regional League lineup.", "C"));
            foreach (var slot in league.Milestones.Where(slot => slot.Earned))
                earned.Add(new("league:" + slot.Definition.Id, league.Region.Name + " / " + slot.Definition.Name,
                    (slot.Definition.Kind switch { "trial" => "Island trial", "grand-trial" => "Grand trial", _ => "Gym badge" }) + " earned in " + league.Region.Name + ".",
                    slot.Definition.Kind switch { "trial" => "T", "grand-trial" => "K", _ => "G" }));
        }
        earned.AddRange(trainer.PveProgress.DefeatedOpponentIds.Select(CommunityRibbon).OfType<TrainerCardBadge>());
        foreach (var achievement in trainer.Frontier.Achievements.Where(entry => entry.Completed))
            earned.Add(new("frontier:" + achievement.Id, achievement.Name, "Frontier achievement", "F"));
        foreach (var objective in trainer.CollectionPoints.Objectives.Where(entry => entry.Completed))
            earned.Add(new("collection:" + objective.Id, objective.Name, "Collection objective completed", "C"));
        if (trainer.StarterChosen) earned.Add(new("partner", "First partner", "Your journey began with your first Pokémon.", "P"));
        foreach (var award in trainer.Pokedex.Journal.Awards.Where(award => award.Earned))
            earned.Add(new("habitat:" + award.Id, award.Name, award.Requirement, "H"));
        earned.AddRange(Podium.Where(badge => trainer.TitleIds.Contains(badge.Id)));
        earned = earned.DistinctBy(entry => entry.Id).ToList();
        var selected = preferences.BadgeIds is null ? earned.Take(MaximumBadges)
            : preferences.BadgeIds.Select(id => TrainerLeagueRecords.BadgeId(id, regions ?? [])).Distinct(StringComparer.Ordinal).Select(id => earned.FirstOrDefault(entry => entry.Id == id))
                .OfType<TrainerCardBadge>().Take(MaximumBadges);
        return new(partner, title, Math.Clamp(preferences.Color, 0, ColorNames.Count - 1), selected.ToList(), earned,
            ResolveCosmetic(preferences.BackgroundId, BackgroundCategory, trainer.TitleIds),
            ResolveCosmetic(preferences.FoilId, FoilCategory, trainer.TitleIds)) { Titles = titles };
    }

    public static string PartnerLabel(PokemonDto pokemon)
    {
        var name = string.IsNullOrWhiteSpace(pokemon.Nickname) ? pokemon.Species : pokemon.Nickname;
        return $"{(pokemon.Shiny ? "★ " : "")}{name} / {pokemon.DisplaySpecies} / Lv. {pokemon.Level}";
    }

    public static string Summary(TrainerSnapshotDto trainer, TrainerCardView card)
    {
        static string Line(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return string.Join(Environment.NewLine,
            $"Magitek Monsters | {Line(trainer.User.VanityCode ?? trainer.User.TrainerId)}",
            $"{card.Title.Name} | Trainer ID: {Line(trainer.User.TrainerId)}",
            $"Partner: {(card.Partner is null ? "None" : Line(PartnerLabel(card.Partner)))}",
            $"Registered: {trainer.CollectionPoints.RegisteredSpecies:N0} species | Shiny species: {trainer.Pokedex.ShinyCaught:N0}",
            $"Trainer wins: {trainer.PveProgress.TotalWins:N0} | Frontier wins: {trainer.Frontier.LifetimeWins:N0}",
            $"Showcase: {(card.Badges.Count == 0 ? "None" : string.Join(" / ", card.Badges.Select(entry => Line(entry.Name))))}");
    }
}
