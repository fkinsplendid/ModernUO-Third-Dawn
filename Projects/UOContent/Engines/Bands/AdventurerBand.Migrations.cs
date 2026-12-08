namespace Server.Engines.Bands;

public partial class AdventurerBand
{
    // v1 adds the grade of the band's weapons.
    private void MigrateFrom(V0Content content)
    {
        _captain = content.Captain;
        _level = content.Level;
        _patrolRange = content.PatrolRange;
        _nextMuster = content.NextMuster;
    }
}
