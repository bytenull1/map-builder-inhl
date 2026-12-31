using System;
using System.Collections.Generic;

namespace MapBuilder;

internal readonly record struct PackIdentity(string PackId, string StationKey)
{
    internal static IEqualityComparer<PackIdentity> IgnoreCaseComparer { get; } = new OrdinalIgnoreCaseEqualityComparer();

    public override string ToString() => $"{PackId}/{StationKey}";

    private sealed class OrdinalIgnoreCaseEqualityComparer : IEqualityComparer<PackIdentity>
    {
        public bool Equals(PackIdentity x, PackIdentity y) =>
            string.Equals(x.PackId, y.PackId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.StationKey, y.StationKey, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(PackIdentity obj) =>
            unchecked(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.PackId) * 397 ^
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.StationKey));
    }
}
