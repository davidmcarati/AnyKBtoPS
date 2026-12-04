namespace InputBridge.Core.Controllers;

/// <summary>Eight-way D-pad direction (hat switch). <see cref="None"/> is neutral.</summary>
public enum DPadDirection : byte
{
    None = 0,
    North,
    NorthEast,
    East,
    SouthEast,
    South,
    SouthWest,
    West,
    NorthWest,
}
