using System;
using System.Linq;
using Dalamud.Bindings.ImGui;
using MagitekMonsters.Models;

namespace MagitekMonsters.Windows;

public sealed partial class MainWindow
{
    private int? pokedexReturnSection;
    private PokedexSourceDto? pendingPokedexSource;
    private float pokedexReturnScroll;

    private void DrawPokedexAcquisition(PokedexEntryDto entry)
    {
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        for (var index = 0; index < entry.Methods.Count; index++)
        {
            var source = entry.Sources.FirstOrDefault(source => source.MethodIndex == index);
            var action = source?.Kind switch
            {
                "event" => "Open event",
                "prize" or "collection" or "frontier" or "paradox" => "View offer",
                "sanctuary" => "View boss",
                _ => null
            };
            var method = entry.Methods[index];
            if (source is not null && action is not null)
            {
                ImGui.PushID(index);
                ImGui.PushTextWrapPos(0);
                ImGui.TextColored(CompanionAccent, source.Label);
                ImGui.PopTextWrapPos();
                SameLineIfFits(action, right);
                if (DrawAccentSmallButton(action, CompanionAccent)) OpenPokedexSource(source);
                ImGui.PopID();
                var heading = source.Label + ": ";
                if (method.StartsWith(heading, StringComparison.Ordinal)) method = method[heading.Length..];
            }
            ImGui.TextWrapped(method);
            ImGui.Spacing();
        }
    }

    private void OpenPokedexSource(PokedexSourceDto source)
    {
        switch (source.Kind)
        {
            case "event": mainSection = 10; break;
            case "sanctuary": mainSection = 9; sanctuaryPreparation = false; break;
            case "prize":
            case "collection":
                openCollectionExchange = false;
                OpenCurrencyShop(source.Kind == "prize" ? "Prize Exchange" : "Collection Exchange");
                break;
            case "frontier":
            case "paradox": OpenFrontier(exchange: true); break;
            default: return;
        }
        pokedexReturnSection = mainSection;
        pendingPokedexSource = source;
    }

    private PokedexSourceDto? TakePokedexSource(string kind)
    {
        if (pendingPokedexSource is not { } source || source.Kind != kind) return null;
        pendingPokedexSource = null;
        return source;
    }

    private bool ReturnToPokedex()
    {
        if (pokedexReturnSection is null) return false;
        if (mainSection != pokedexReturnSection)
        {
            ClearPokedexShortcut();
            return false;
        }
        if (!DrawAccentSmallButton("‹ Back to Pokédex", CompanionAccent)) return false;
        ClearPokedexShortcut();
        mainSection = 6;
        ImGui.SetScrollY(pokedexReturnScroll);
        return true;
    }

    private void ClearPokedexShortcut()
    {
        pokedexReturnSection = null;
        pendingPokedexSource = null;
    }
}
