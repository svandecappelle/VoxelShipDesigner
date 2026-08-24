namespace ShipDesign.App.Sculpting;

/// <summary>What the brush does where it lands.</summary>
public enum SculptTool
{
    /// <summary>Puts a voxel against the face that was clicked -- the block-game convention, and
    /// the only one that lets a shape be built outward without first aiming at empty space.</summary>
    Place,

    /// <summary>Clears the voxel that was clicked.</summary>
    Erase,

    /// <summary>Leaves the shape alone and changes what the voxel is made of: plating into a port
    /// light, hull into a marking. The one tool that cannot break a ship.</summary>
    Paint,
}
