using System;

namespace Multiplayer.Client;

internal sealed class HskFactionReturn(int home)
{
    private bool requested;

    internal bool Ready(int assigned, int local, int created, Action requestHome)
    {
        if (!requested && assigned == created && local == created)
        {
            requestHome();
            requested = true;
        }
        return requested && assigned == home && local == home;
    }
}
