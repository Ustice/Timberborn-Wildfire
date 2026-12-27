namespace Wildfire.Timberborn.FireBell;

internal enum ShoreOffer { Offered, NoStorage, NoShore, Blocked }

// One pass over eligible volunteers. Keep just one blocked departure for
// a detour and, when permitted, the failed shore attempts in search order.
internal struct BrigadeSurvey<TVolunteer> where TVolunteer : struct
{
    private readonly bool _considerTanks;
    private bool _distant, _nearby, _missedApproach;
    private BellStandby? _tripFailure;
    private int _blocked, _chosen;

    internal BrigadeSurvey(bool considerTanks) : this() => _considerTanks = considerTanks;

    internal BellStandby Standby => _tripFailure ??
        (_missedApproach ? BellStandby.NoApproach : BellStandby.NoVolunteer);
    internal bool OnlyDistant => _distant && !_nearby;
    internal TVolunteer? Detour { get; private set; }
    internal int NextTurn => _chosen + 1 < _blocked ? _chosen + 1 : 0;
    internal List<TVolunteer>? BackupCandidates { get; private set; }

    internal void OutsideRange() => _distant = true;

    internal void MissedApproach()
    {
        _nearby = true;
        _missedApproach = true;
    }

    internal void ConsiderDetour(TVolunteer worker, int turn)
    {
        MissedApproach();
        // If a shift change removed this turn, fall back to the first worker.
        int index = _blocked++;
        if (index != 0 && index != turn) return;
        _chosen = index;
        Detour = worker;
    }

    internal bool RecordShore(TVolunteer worker, ShoreOffer result)
    {
        _nearby = true;
        if (result == ShoreOffer.Offered) return true;

        if (_considerTanks) (BackupCandidates ??= new()).Add(worker);

        // A blocked trip has a hazard the player can locate. Keep that
        // warning through other workers' storage and water shortages.
        _tripFailure = (_tripFailure, result) switch
        {
            (BellStandby.NoApproach, _) or (_, ShoreOffer.Blocked) => BellStandby.NoApproach,
            (BellStandby.NoShore, _) or (_, ShoreOffer.NoShore) => BellStandby.NoShore,
            (_, ShoreOffer.NoStorage) => BellStandby.NoStorage,
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
        return false;
    }
}
