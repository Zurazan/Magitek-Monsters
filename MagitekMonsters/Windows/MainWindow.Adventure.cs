using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Contracts;
using MagitekMonsters.Models;
using MagitekMonsters.Services;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private PokedexDto? adventurePokedex;
    private HashSet<string> adventureCaughtForms = [];
    private HashSet<string> adventureCaughtSpecies = [];
    private bool adventureNotCaughtOnly;
    private EncounterConditions? adventureConditions;
    private sealed record GuideEntry(string Species, bool Caught, string Wish, int Weight);
    private sealed record GuideCache(HabitatDto Habitat, PokedexDto Dex, CollectionWishlistPreferences Wishlist,
        string? Period, string? Weather, GuideEntry[] Entries, int Caught, int Weight)
    {
        public (bool Missing, bool Wishlist, int Selection)? Filter;
        public AdventurePoolView Visible;
    }
    private GuideCache? fieldGuide;

    private GuideCache GetGuide(HabitatDto current)
    {
        var preferences = LocalWishlist();
        var period = adventureConditions?.Period;
        var weather = adventureConditions?.Weather;
        if (fieldGuide is { } guide && ReferenceEquals(guide.Habitat, current) && ReferenceEquals(guide.Dex, trainer!.Pokedex)
            && ReferenceEquals(guide.Wishlist, preferences) && guide.Period == period && guide.Weather == weather) return guide;
        var entries = current.Species.Select(s => new GuideEntry(s, IsSpeciesRegistered(s), AdventureWishlistLabel(s), EncounterWeight(s))).ToArray();
        return fieldGuide = new(current, trainer!.Pokedex, preferences, period, weather, entries, entries.Count(e => e.Caught), entries.Sum(e => e.Weight));
    }
    private (string Habitat, string Theme, bool Night, string Resource) bannerScene;
    private bool showHabitatJournal;
    private bool incompleteHabitatsOnly;

    private bool IsSpeciesRegistered(string species)
    {
        if (trainer is null) return false;
        RefreshRegisteredSpecies(trainer.Pokedex);
        return SpeciesDisplayCatalog.IsCaught(species, adventureCaughtForms, adventureCaughtSpecies);
    }

    private bool IsFormRegistered(string form)
    {
        if (trainer is null) return false;
        RefreshRegisteredSpecies(trainer.Pokedex);
        return adventureCaughtForms.Contains(SpriteNames.Normalize(form));
    }

    private void RefreshRegisteredSpecies(PokedexDto pokedex)
    {
        if (!ReferenceEquals(adventurePokedex, pokedex))
        {
            adventurePokedex = pokedex;
            adventureCaughtForms = adventurePokedex.CaughtForms.Select(SpriteNames.Normalize).ToHashSet();
            adventureCaughtSpecies = adventurePokedex.CaughtSpecies.Select(SpriteNames.Normalize).ToHashSet();
        }
    }

    private void DrawAdventureFieldGuide(uint territoryId, TerritoryContextInfo context)
    {
        var journal = trainer!.Pokedex.Journal;
        if (showHabitatJournal && journal.Total > 0)
        {
            DrawHabitatJournal(journal, territoryId);
            return;
        }
        if (habitat is not { } current || loadedTerritory != territoryId)
        {
            DrawSectionHeader("ADVENTURE", context.LocalizedName);
            ImGui.TextWrapped("Survey this territory to discover its wild Pokémon.");
            ImGui.BeginDisabled(busy || territoryId == 0 || evolutionHabitatBusy);
            if (DrawAccentButton(evolutionHabitatBusy ? "Surveying..." : "Survey current area", new Vector2(200, 34) * CompanionScale, CompanionAccent))
                Run(() => LoadHabitat(territoryId, context), $"Surveying {context.LocalizedName}...");
            ImGui.EndDisabled();
            ImGui.SameLine();
            DrawCompactAdventureButton();
            DrawFieldReportCards(territoryId, allowJoin: false);
            return;
        }

        RefreshRegisteredSpecies(trainer.Pokedex);
        UpdateAdventureConditions(current, territoryId);
        var guide = GetGuide(current);
        var caught = guide.Caught;
        var complete = caught > 0 && caught == current.Species.Count;
        if (!complete) { tracking = false; targetIndex = 0; }
        if (targetIndex > current.Species.Count) targetIndex = 0;
        var local = LocalFieldReport(territoryId);
        if (joinedOutbreak != local) joinedOutbreak = null;
        DrawHabitatBanner(current, caught);
        DrawFieldReportCards(territoryId, allowJoin: true);
        DrawAdventureControls(territoryId, context, current.Species.Count - caught);
        if (CompactAdventureOpen) return;
        var layout = DrawAdventureGrid(current, local, guide);
        DrawAdventureFooter(layout);
        DrawCollectionWishlist(current.Species);
        CheckWalking(territoryId, context);
    }

    private void UpdateAdventureConditions(HabitatDto current, uint territory)
    {
        if (!current.DynamicEncounters) { adventureConditions = null; return; }
        var environment = evolutionEnvironment?.TerritoryId == territory ? evolutionEnvironment : null;
        var minute = environment?.EorzeaMinute ?? EncounterConditions.EorzeaMinute(DateTimeOffset.UtcNow);
        var weather = environment?.WeatherName;
        if (adventureConditions is not { } last || last.Minute != minute || last.Weather != weather)
            adventureConditions = new(minute, weather);
    }

    private void DrawHabitatBanner(HabitatDto current, int caught)
    {
        var scale = CompanionScale;
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var height = (ImGui.GetContentRegionAvail().Y >= 720 * scale ? 158 : 134) * scale;
        var size = new Vector2(width, height);
        var bottom = pos + size;
        var offer = adventureOffer?.Pokemon;
        var subject = offer?.Appearance ?? AdventureTarget;
        var limit = width * (subject is null ? .90f : .65f) - 16 * scale;
        var left = pos.X + 16 * scale;
        var night = adventureConditions is { } clock ? clock.Period == "Night" : IsNight();
        if (bannerScene.Habitat != current.Id || bannerScene.Theme != current.ThemeId || bannerScene.Night != night)
            bannerScene = (current.Id, current.ThemeId, night, HabitatScene(current.Id, current.ThemeId, "", night).Resource);
        if (Plugin.TextureProvider?.GetFromManifestResource(typeof(MainWindow).Assembly, bannerScene.Resource)?.GetWrapOrDefault() is { } texture)
        {
            var half = Math.Min(104, height * texture.Width / (2 * width));
            var mid = Math.Clamp(68, half, 210 - half);
            draw.AddImage(texture.Handle, pos, bottom, new Vector2(0, (mid - half) / texture.Height),
                new Vector2(1, (mid + half) / texture.Height));
        }
        else draw.AddRectFilled(pos, bottom, ImGui.GetColorU32(CommandNavy));
        var dark = ImGui.GetColorU32(new Vector4(.045f, .075f, .115f, .95f));
        var shade = ImGui.GetColorU32(new Vector4(.045f, .075f, .115f, .72f));
        var edge = pos.X + width * (width < 560 * scale ? .60f : .42f);
        draw.AddRectFilledMultiColor(pos, new Vector2(edge, bottom.Y), dark, shade, shade, dark);
        draw.AddRectFilledMultiColor(new Vector2(edge, pos.Y), bottom, shade, 0, 0, shade);
        var cost = DrawWildDefeatCost(new Vector2(bottom.X, pos.Y));
        if (subject is not null)
        {
            var side = Math.Min(width * .29f, height * .77f);
            var center = pos.X + width * .75f;
            var startY = center + side / 2 > cost.X - 6 * scale ? cost.Y + 4 * scale : pos.Y;
            side = Math.Min(side, bottom.Y - startY - 5 * scale);
            DrawPokemonImageAt(subject, false, new Vector2(center - side / 2, startY + (bottom.Y - startY - side) * .44f), new Vector2(side), offer?.Gender);
            limit = Math.Min(limit, center - side / 2 - left - 6 * scale);
        }
        var top = pos.Y + (height - 110 * scale) / 2;
        void Label(string text, float offset, Vector4 colour, float zoom = 1)
        {
            var start = new Vector2(left, top + offset * scale);
            var available = offset == 0 ? Math.Min(limit, cost.X - left - 8 * scale) : limit;
            var clipped = ImGui.CalcTextSize(text).X * zoom > available;
            if (clipped && zoom > 1) zoom = 1;
            draw.PushClipRect(start, new Vector2(left + available, bottom.Y), true);
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * zoom, start, ImGui.GetColorU32(colour), text);
            draw.PopClipRect();
            if (clipped && ImGui.IsMouseHoveringRect(start, start + new Vector2(available, ImGui.GetTextLineHeight() * zoom)))
                ImGui.SetTooltip(text);
        }
        if (adventureOffer is { } encounter && offer is not null)
        {
            Label($"{(ManualSearch ? "WILD ENCOUNTER" : "WALKING ENCOUNTER")} / {current.Name}", 0, CompanionAccent);
            Label($"A wild {SpeciesDisplayCatalog.Name(offer.DisplaySpecies)} appeared!", 23, Vector4.One, 1.28f);
            var level = $"Lv. {offer.Level}";
            Label(level, 53, Vector4.One);
            var details = new Vector2(left + ImGui.CalcTextSize(level).X + 10 * scale, top + 53 * scale);
            var types = (SpeciesDisplayCatalog.Get(offer.DisplaySpecies) ?? SpeciesDisplayCatalog.Get(offer.Species))?.Types ?? [];
            ImGui.SetCursorScreenPos(details);
            details.X += DrawTypeBadges(types, left + limit - details.X - 25 * scale) + 8 * scale;
            var (caughtEntry, newForm) = WildRegistration(offer.DisplaySpecies, current);
            DrawAdventureBall(details, caughtEntry, newForm ? $"{offer.Species} is registered. This form is new." : null);
            ImGui.SetCursorScreenPos(new Vector2(left, top + 79 * scale));
            ImGui.BeginDisabled(busy);
            ImGui.BeginDisabled(!PartyReady || CollectionEditRestriction is not null);
            if (DrawAccentButton("Battle", new Vector2(95, 31) * scale, CompanionAccent))
                Run(() => RespondToOffer(encounter, false), "Starting wild battle...");
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Shiny status is revealed in battle. Leaving the area dismisses this encounter.");
            ImGui.SameLine();
            if (DrawAccentButton("Ignore", new Vector2(85, 31) * scale, CompanionMuted))
                Run(() => RespondToOffer(encounter, true), "Continuing exploration...");
            ImGui.EndDisabled();
            ImGui.SetCursorScreenPos(pos);
        }
        else
        {
            var theme = inHousingInterior ? "HOUSING INTERIOR" : current.Theme.ToUpperInvariant() + " HABITAT";
            Label($"ADVENTURE / {theme}{(current.Catalogued ? "" : " (provisional)")}", 0, CompanionAccent);
            Label(current.Name, 22, Vector4.One, 1.35f);
            var levels = $"Wild Lv. {current.MinLevel}-{current.MaxLevel}";
            var conditions = adventureConditions;
            var details = conditions is { } c ? $"{levels}    {c.Weather ?? "Weather unavailable"}    {c.Minute / 60:00}:{c.Minute % 60:00} ET" : levels;
            Label(details, 53, Vector4.One);
            var total = current.Species.Count;
            var progress = caught == total && total > 0 ? "Habitat complete" : "Habitat progress";
            Label($"{progress}     {caught} / {total} caught", 80, Vector4.One);
            var step = Math.Min(limit, 277 * scale) / Math.Max(1, total);
            for (var i = 0; i < total; i++)
            {
                var cell = new Vector2(left + i * step, top + 104 * scale);
                draw.AddRectFilled(cell, cell + new Vector2(Math.Max(1, step - 2 * scale), 5 * scale),
                    ImGui.GetColorU32(i < caught ? new Vector4(.48f, .88f, .67f, 1) : new Vector4(.32f, .38f, .44f, 1)), scale);
            }
            if (ImGui.IsMouseHoveringRect(new Vector2(left, top + 50 * scale), new Vector2(left + limit, top + 73 * scale)))
            {
                var boosts = conditions is { } env ? $"\n{env.Period} bonus: {string.Join(", ", env.TimeTypes)}" +
                    (env.WeatherBoost.Length > 0 ? $"\nWeather bonus: {string.Join(", ", env.WeatherBoost)}" : "") : "";
                ImGui.SetTooltip($"{current.Name} / {current.Theme}\n{details}{boosts}\nPreviously registered Pokémon count. Rare visitors are optional.");
            }
        }
        ImGui.Dummy(size);
    }

    private void DrawAdventureControls(uint territory, TerritoryContextInfo context, int missing)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = width >= 655 * scale ? 3 : width >= 440 * scale ? 2 : 1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(10, 9) * scale);
        ImGui.PushStyleColor(ImGuiCol.TableRowBg, CompanionSurface);
        ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, CompanionSurface);
        if (ImGui.BeginTable("AdventureControls", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableNextColumn();
            ImGui.TextColored(CompanionMuted, "Encounter mode");
            ImGui.BeginDisabled(busy || adventureOffer is not null);
            var half = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2;
            if (DrawCompanionSegment("Exploration", !tracking, half))
            {
                tracking = false;
                joinedOutbreak = null;
                targetIndex = inspectedSpecies = 0;
                walk = default;
            }
            ImGui.SameLine();
            var locked = missing != 0 || habitat!.Species.Count == 0;
            ImGui.BeginDisabled(locked);
            if (DrawCompanionSegment("Tracking", tracking, -1))
            {
                tracking = true;
                joinedOutbreak = null;
                adventureWishlistOnly = adventureNotCaughtOnly = false;
                walk = default;
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(locked ? "Catch every native Pokémon in this area to unlock Tracking." : "Choose a species to increase its encounter rate.");
            ImGui.EndDisabled();
            ImGui.TableNextColumn();
            ImGui.TextColored(CompanionMuted, inHousingInterior ? "Manual only indoors" : "Encounter method");
            ImGui.SameLine();
            DrawCompactAdventureButton();
            ImGui.BeginDisabled(busy || adventureOffer is not null || inHousingInterior);
            if (DrawCompanionSegment("Walking", !ManualSearch, half)) SetManual(false);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Find Pokémon on foot or while riding or flying your mount.");
            ImGui.SameLine();
            if (DrawCompanionSegment("Manual", ManualSearch, -1)) SetManual(true);
            ImGui.EndDisabled();
            if (columns == 3)
            {
                ImGui.TableNextColumn();
                DrawEncounterAction(territory, context, missing);
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar();
        if (columns < 3) DrawEncounterAction(territory, context, missing);
    }

    private void DrawCompactAdventureButton()
    {
        ImGui.BeginDisabled(busy);
        if (DrawAccentSmallButton("Compact##Adventure", CompanionAccent)) OpenCompactAdventure();
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Open the Adventure mini window.");
    }

    private void SetManual(bool manual)
    {
        if (plugin.Configuration.ManualAdventure == manual) return;
        plugin.Configuration.ManualAdventure = manual;
        plugin.Configuration.Save();
        walk = default;
    }

    private void DrawEncounterAction(uint territory, TerritoryContextInfo context, int missing)
    {
        var size = new Vector2(-1, 30 * CompanionScale);
        if (!PartyReady)
        {
            var empty = trainer!.Party.Count == 0;
            ImGui.TextColored(CenterAccent, empty ? "Your party is empty." : "Your party has fainted.");
            if (DrawAccentButton(empty ? "Open PC Storage" : "Pokémon Center", size, CenterAccent)) mainSection = empty ? 2 : 1;
            return;
        }
        if (adventureOffer is not null)
        {
            if (!ManualSearch)
            {
                ImGui.TextColored(CompanionAccent, "Keep moving to pass by.");
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"Move {AdventureWalk.WalkAwayDistance} yalms to leave this encounter. You can stop for as long as you like.");
            }
            ImGui.TextWrapped("Shiny status is revealed in battle.");
            return;
        }
        var target = AdventureTarget;
        var needsTarget = tracking && target is null;
        var prompt = needsTarget ? "Choose a target below" : target is not null ? SpeciesDisplayCatalog.Name(target) :
            missing > 0 ? $"Catch {missing} more to unlock Tracking" : "Tracking unlocked";
        if (ManualSearch)
            DrawManualAdventureSearch(territory, context, target, size);
        else
        {
            var paused = !CanWalk(territory);
            var coolingDown = DateTimeOffset.UtcNow < walkSearchRetryAt;
            ImGui.TextColored(paused ? CompanionMuted : PokemonGreen, coolingDown ? "Waiting for the server" : paused ? "Walking paused" : "Walking active");
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(AdventureSearchHint(target));
        }
        DrawClippedText(prompt, ImGui.GetContentRegionAvail().X, CompanionMuted);
    }

    private void DrawManualAdventureSearch(uint territory, TerritoryContextInfo context, string? target, Vector2 size)
    {
        var label = target is null ? "Search for Pokémon" : $"Search for {SpeciesDisplayCatalog.Name(target)}";
        if (ImGui.CalcTextSize(label).X + 16 * CompanionScale > ImGui.GetContentRegionAvail().X)
            label = target is null ? "Search" : "Search for target";
        ImGui.BeginDisabled(CollectionLocked || RogueRunActive || tracking && target is null || habitat!.Species.Count == 0 || territory == 0);
        if (DrawAccentButton(label + "###WildSearch", size, PokemonGreen))
            Run(() => Search(territory, context, false), $"Searching {context.LocalizedName}...");
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(tracking && target is null ? "Choose a target in Adventure first." : AdventureSearchHint(target));
    }

    private string AdventureSearchHint(string? target) =>
        LocalFieldReport(loadedTerritory) switch
        {
            { Rare: true } => "20% chance of a rare visitor on every search.",
            { Rare: false } outbreak when outbreak.Species == target => "Guaranteed while the outbreak lasts.",
            _ => target is null ? "Search the whole habitat. Hover a Pokémon for odds." : "65% direct chance. Otherwise, roll from the area pool."
        };

    private AdventureGrid DrawAdventureGrid(HabitatDto current, FieldReportDto? report, GuideCache guide)
    {
        var scale = CompanionScale;
        var width = ImGui.GetContentRegionAvail().X;
        var caption = tracking && joinedOutbreak is null ? "Select your target" : "Pokémon in this area";
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(caption);
        var filters = ImGui.CalcTextSize("AllMissingWishlist").X + 64 * scale;
        if (width > filters + ImGui.CalcTextSize(caption).X + 16 * scale) ImGui.SameLine(width - filters);
        if (DrawAccentSmallButton("All", !adventureNotCaughtOnly && !adventureWishlistOnly ? CompanionAccent : CompanionMuted))
            adventureWishlistOnly = adventureNotCaughtOnly = false;
        ImGui.SameLine();
        if (DrawAccentSmallButton("Missing", adventureNotCaughtOnly ? CompanionAccent : CompanionMuted))
        { adventureNotCaughtOnly = true; adventureWishlistOnly = false; }
        ImGui.SameLine();
        if (DrawAccentSmallButton("Wishlist", adventureWishlistOnly ? PokemonYellow : CompanionMuted))
        { adventureWishlistOnly = true; adventureNotCaughtOnly = false; }
        var preferences = guide.Wishlist;
        var filter = (adventureNotCaughtOnly, adventureWishlistOnly, inspectedSpecies);
        if (guide.Filter != filter)
        {
            guide.Filter = filter;
            guide.Visible = AdventurePoolFilter.Apply(current.Species, adventureNotCaughtOnly, inspectedSpecies, IsSpeciesRegistered,
                adventureWishlistOnly, appearance => CollectionWishlist.MatchAppearance(preferences, appearance) != WishlistAvailability.None);
        }
        var pool = guide.Visible;
        inspectedSpecies = pool.TargetIndex;
        var selectionHeight = inspectedSpecies > 0 && adventureOffer is null ? ImGui.GetFrameHeightWithSpacing() : 0;
        var layout = AdventureLayout.FieldGuide(width - ImGui.GetStyle().ScrollbarSize, ImGui.GetContentRegionAvail().Y - selectionHeight,
            scale, ImGui.GetTextLineHeight(), pool.SpeciesIndices.Length);
        var total = guide.Weight;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.BeginChild("AdventureSpeciesGrid", new Vector2(0, layout.GridHeight), false))
        {
            if (current.Species.Count == 0) ImGui.TextWrapped("No wild Pokémon are available in this territory.");
            else if (pool.SpeciesIndices.Length == 0)
                ImGui.TextWrapped(adventureWishlistOnly ? "No wishlist entries match this habitat." : "You've caught every Pokémon in this habitat.");
            else
            {
                ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 3) * scale);
                if (ImGui.BeginTable("AdventureFieldGuide", layout.Columns, ImGuiTableFlags.SizingStretchSame))
                {
                    foreach (var index in pool.SpeciesIndices)
                    {
                        ImGui.TableNextColumn();
                        if (!DrawAdventureSpeciesCard(guide.Entries[index], index + 1 == inspectedSpecies, report, total, layout.CardHeight)) continue;
                        inspectedSpecies = inspectedSpecies == index + 1 ? 0 : index + 1;
                        if (tracking && joinedOutbreak is null) targetIndex = index + 1;
                    }
                    ImGui.EndTable();
                }
                ImGui.PopStyleVar();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        if (inspectedSpecies <= 0 || adventureOffer is not null) return layout;
        var appearance = current.Species[inspectedSpecies - 1];
        var display = SpeciesDisplayCatalog.Get(appearance);
        var kind = display is { Form.Length: > 0 } ? "form" : "species";
        var id = kind == "form" ? display!.Name : display?.BaseSpecies ?? appearance;
        var right = ImGui.GetCursorScreenPos().X + width;
        ImGui.TextColored(CompanionAccent, SpeciesDisplayCatalog.Name(appearance));
        SameLineIfFits("Unpin from wishlist", right);
        DrawWishlistPin(kind, id, CollectionWishlist.Contains(preferences, kind, id) ? "Unpin from wishlist" : "Add to wishlist");
        if (!tracking && joinedOutbreak is null && guide.Caught == current.Species.Count)
        {
            SameLineIfFits("Track", right);
            if (DrawAccentSmallButton("Track", PokemonGreen)) { tracking = true; targetIndex = inspectedSpecies; }
        }
        return layout;
    }

    private int EncounterWeight(string species) => adventureConditions?.Weight(SpeciesDisplayCatalog.Get(species)?.Types ?? []) ?? 1;

    private static bool DrawAdventureBall(Vector2 pos, bool caught, string? hint = null)
    {
        var size = new Vector2(16 * CompanionScale);
        EmeraldUi.Draw(caught ? "caught" : "emptyball", pos, size);
        if (!ImGui.IsMouseHoveringRect(pos, pos + size)) return false;
        ImGui.SetTooltip(hint ?? (caught ? "Registered in your Pokédex" : "Missing from your Pokédex"));
        return true;
    }

    private bool DrawAdventureSpeciesCard(GuideEntry entry, bool inspected, FieldReportDto? report, int total, float height)
    {
        var scale = CompanionScale;
        var (species, caught, wish, weight) = entry;
        var revealed = caught || Seen(species) || wish.Length > 0 || report?.Species == species;
        var target = AdventureTarget;
        var selected = target == species;
        var guaranteed = report is { Rare: false } && report.Species == target;
        var chance = AdventureLayout.Probability(weight, total, target is not null, selected, guaranteed, report?.Rare == true);
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), height);
        var clickable = revealed && adventureOffer is null && !busy;
        var clicked = ImGui.InvisibleButton($"AdventureSpecies##{species}", size) && clickable;
        var hovered = ImGui.IsItemHovered();
        if (hovered && clickable) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        var highlighted = inspected || selected;
        draw.AddRectFilled(min, max, ImGui.GetColorU32(highlighted ? new Vector4(.15f,.2f,.28f,1) :
            hovered && clickable ? new Vector4(.16f,.17f,.21f,1) : CompanionSurface), 4 * scale);
        draw.AddRect(min, max, ImGui.GetColorU32(highlighted || hovered && clickable ? CompanionAccent : CompanionPanelBorder), 4 * scale);
        var side = Math.Min(47 * scale, height - 12 * scale);
        if (GetFrontSprite(species, false, null) is { } sprite)
            DrawFittedSpriteAt(sprite.Texture, sprite.Region, min + new Vector2(7 * scale, (height - side) / 2),
                new Vector2(side), revealed ? uint.MaxValue : ImGui.GetColorU32(new Vector4(.30f,.33f,.41f,1)));
        var name = revealed ? SpeciesDisplayCatalog.Name(species) : "???";
        var types = revealed ? SpeciesDisplayCatalog.Get(species)?.Types ?? [] : Array.Empty<string>();
        var odds = chance.ToString(chance is 0 or 1 ? "P0" : "P1");
        var oddsWidth = ImGui.CalcTextSize(odds).X;
        var line = Math.Max(ImGui.GetTextLineHeight(), 16 * scale);
        var stacked = types.Length > 0 && size.X < (61 + 37 * types.Length + 12) * scale + oddsWidth;
        var content = line * (stacked ? 3 : 2) + (stacked ? 6 : 5) * scale;
        var text = min + new Vector2(61 * scale, (height - content) / 2);
        draw.PushClipRect(new Vector2(text.X, min.Y), max - new Vector2(6 * scale, 0), true);
        draw.AddText(text, ImGui.GetColorU32(selected ? CompanionAccent : revealed ? Vector4.One : CompanionMuted), name);
        var second = text + new Vector2(0, line + (stacked ? 3 : 5) * scale);
        for (var i = 0; i < types.Length; i++)
            DrawInlineType(types[i], second + new Vector2(i * 37 * scale, 0), 32 * scale, TypeColor(types[i]));
        var oddsPos = stacked ? second + new Vector2(0, line + 3 * scale) :
            types.Length == 0 ? second : new Vector2(max.X - oddsWidth - 10 * scale, second.Y);
        draw.AddText(oddsPos, ImGui.GetColorU32(selected ? CompanionAccent : CompanionMuted), odds);
        draw.PopClipRect();
        var overBall = DrawAdventureBall(new Vector2(min.X + 40 * scale, max.Y - 19 * scale), caught);
        if (wish.Length > 0) draw.AddText(min + new Vector2(4, 1) * scale, ImGui.GetColorU32(PokemonYellow), "★");
        if (hovered && !overBall)
        {
            var hint = selected ? joinedOutbreak is null ? "Current Tracking target" : "Mass Outbreak" :
                tracking && joinedOutbreak is null ? "Select to track." : "Select for wishlist options.";
            ImGui.SetTooltip(revealed
                ? $"{name}   /   {odds} encounter chance\n{weight}x habitat weight{(wish.Length > 0 ? "\n" + wish : "")}\n{hint}"
                : $"Undiscovered Pokémon   /   {odds}\nEncounter it to reveal this entry.");
        }
        return clicked;
    }

    private void DrawAdventureFooter(AdventureGrid layout)
    {
        var scale = CompanionScale;
        var columns = layout.StackedActions ? 2 : 4;
        var gap = 7 * scale;
        var width = (ImGui.GetContentRegionAvail().X - gap * (columns - 1)) / columns;
        var height = AdventureLayout.ShortcutHeight(scale, ImGui.GetTextLineHeight());
        var index = 0;
        bool Shortcut(string title, string detail, string icon, Vector4 accent)
        {
            if (index++ % columns != 0) ImGui.SameLine(0, gap);
            var clicked = DrawAccentButton($"##Adventure{title}", new Vector2(width, height), accent);
            if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var draw = ImGui.GetWindowDrawList();
            var min = ImGui.GetItemRectMin();
            var max = ImGui.GetItemRectMax();
            var line = ImGui.GetTextLineHeight();
            var inset = 10 * scale;
            var textWidth = Math.Max(ImGui.CalcTextSize(title).X, ImGui.CalcTextSize(detail).X);
            if (textWidth + 58 * scale <= width &&
                EmeraldUi.Draw(icon, min + new Vector2(inset, (height - 32 * scale) / 2), new Vector2(32 * scale)))
                inset += 39 * scale;
            var text = min + new Vector2(inset, height / 2 - line - 2 * scale);
            draw.PushClipRect(min, max - new Vector2(6 * scale, 0), true);
            draw.AddText(text, ImGui.GetColorU32(Vector4.One), title);
            draw.AddText(text + new Vector2(0, line + 4 * scale), ImGui.GetColorU32(accent), detail);
            draw.PopClipRect();
            return clicked;
        }

        var journal = trainer!.Pokedex.Journal;
        ImGui.BeginDisabled(journal.Total == 0);
        if (Shortcut("Habitats", $"{journal.Completed} / {journal.Total} complete", "item/leafstone", PokemonGreen))
            showHabitatJournal = true;
        ImGui.EndDisabled();
        var highlight = Math.Clamp(plugin.Configuration.FieldReportHighlights, 0, ReportHighlights.Length - 1);
        if (Shortcut("Report settings", ReportHighlights[highlight], "item/soothebell", CompanionAccent))
            ImGui.OpenPopup("FieldReportSettings");
        var pins = LocalWishlist().Pins.Count;
        if (Shortcut("Wishlist", pins == 0 ? "No pins" : $"{pins} pinned", "item/starsweet", PokemonYellow))
            requestCollectionWishlist = true;
        var resume = trainer.ActiveRaidId is not null || raidRoom?.Status is "lobby" or "active" || raidRoom?.CaptureState == "pending";
        if (Shortcut("Raid dens", resume ? "Resume raid" : "Browse dens", "item/terashard", PokemonBlue))
        {
            if (trainer.ActiveRaidId is { } activeId && raidRoom?.Id != activeId || !resume) { raidRoom = null; raidBoard = null; }
            mainSection = 12;
            raidRefreshRequested = true;
            nextRaidPollAt = DateTimeOffset.MinValue;
        }
        DrawFieldReportPopup(settingsOnly: true);
    }
}
