using System;
using Server.Engines.TownLife;
using Server.Mobiles;

namespace Server.Engines.Bands;

/// <summary>
/// The bands' doings, told in town: a band setting out, a band lost, a band's great kill. Recorded as
/// <see cref="TownNews"/>, so town criers proclaim it and townsfolk gossip about it.
/// </summary>
public static class BandNews
{
    // Fearsome enough to be news: ogre lords and up, as for players' kills.
    private const int NewsworthyFame = 10000;

    /// <summary>
    /// The least time between one band's great kills making news. An ogre lord's island would
    /// otherwise fill the criers' lists with nothing else.
    /// </summary>
    public static TimeSpan KillNewsCooldown { get; private set; }

    public static void Configure()
    {
        KillNewsCooldown = ServerConfiguration.GetOrUpdateSetting("bands.killNewsCooldown", TimeSpan.FromHours(3));
    }

    public static void OnSetOut(BandCaptain captain) => Record(NewsKind.BandSetOut, captain, null);

    public static void OnLost(BandCaptain captain) =>
        Record(NewsKind.BandLost, captain, captain.LastKiller is BaseCreature killer ? killer.Name : null);

    /// <summary>A band killed <paramref name="dead"/>: news if it's fearsome and the band hasn't been in the news for a kill lately.</summary>
    public static void OnKill(BandCaptain captain, BaseCreature dead)
    {
        if (dead.Fame < NewsworthyFame || captain.Band is not { } band || Core.Now < band.NextKillNews)
        {
            return;
        }

        if (Record(NewsKind.BandBigKill, captain, dead.Name))
        {
            band.NextKillNews = Core.Now + KillNewsCooldown;
        }
    }

    private static bool Record(NewsKind kind, BandCaptain captain, string what)
    {
        if (!TownLifeSystem.Enabled || captain == null || captain.Map == null || captain.Map == Map.Internal)
        {
            return false;
        }

        TownNews.Add(
            new NewsItem
            {
                Kind = kind, WhoName = captain.Name, What = what, Where = TownNews.PlaceName(captain), When = Core.Now
            }
        );

        return true;
    }
}
