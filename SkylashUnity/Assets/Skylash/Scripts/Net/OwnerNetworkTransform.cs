using Unity.Netcode.Components;

namespace Skylash
{
    /// <summary>
    /// Owner-authoritative NetworkTransform: each player moves their own character with zero input lag
    /// (essential for grappling at 50 m/s). The server validates hits instead of movement.
    /// </summary>
    public class OwnerNetworkTransform : NetworkTransform
    {
        protected override bool OnIsServerAuthoritative() => false;
    }
}
