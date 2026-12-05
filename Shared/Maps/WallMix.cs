namespace SteambirdsShared;

// Which wall set a floor tile uses when a map lists more than one (floor.wallSets).
// The same tile always gets the same set: the server and the map editor share this function.
public static class WallMix
{
    public static int Index(int tileA, int tileB, int count)
    {
        if (count <= 1) return 0;
        unchecked
        {
            uint hash = (uint)(tileA * 374761393) ^ (uint)(tileB * 668265263);
            hash ^= hash >> 13;
            hash *= 1274126177u;
            return (int)(hash % (uint)count);
        }
    }
}
