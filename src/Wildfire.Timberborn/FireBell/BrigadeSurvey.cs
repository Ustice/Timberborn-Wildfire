namespace Wildfire.Timberborn.FireBell;

internal enum ShoreOffer { Offered, NoStorage, NoShore, Blocked }

// One pass over eligible volunteers. Keep just one blocked departure for
// a detour and, when permitted, the failed shore attempts in search order.
internal struct BrigadeSurvey<TVolunteer> where TVolunteer : struct
{
    private readonly bool _considerTanks;
    private bool _distant, _nearby;
    private int _blocked, _chosen;

    internal BrigadeSurvey(bool considerTanks) : this()
    {
        _considerTanks = considerTanks;
        Standby = BellStandby.NoVolunteer;
    }

    internal BellStandby Standby { get; private set; }
    internal bool OnlyDistant => _distant && !_nearby;
    internal TVolunteer? Detour { get; private set; }
    internal int NextTurn => _chosen + 1 < _blocked ? _chosen + 1 : 0;
    internal List<TVolunteer>? BackupCandidates { get; private set; }

    internal void OutsideRange() => _distant = true;

    internal void MissedApproach()
    {
        _nearby = true;
        if (Standby == BellStandby.NoVolunteer) Standby = BellStandby.NoApproach;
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

        // A worker without return space learned nothing about the shore.
        Standby = result switch
        {
            ShoreOffer.NoStorage when Standby == BellStandby.NoShore => Standby,
            ShoreOffer.NoStorage => BellStandby.NoStorage,
            ShoreOffer.NoShore => BellStandby.NoShore,
            ShoreOffer.Blocked => BellStandby.NoApproach,
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
        if (_considerTanks) (BackupCandidates ??= new()).Add(worker);
        return false;
    }
}
