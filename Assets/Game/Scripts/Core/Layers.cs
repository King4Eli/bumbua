namespace Bumbua
{
    /// <summary>Physics layers used by the game (configured by the editor setup in TagManager).</summary>
    public static class Layers
    {
        public const int Default = 0;
        public const int Player = 8;
        public const int Vehicles = 9;
        public const int Pedestrians = 10;
        public const int World = 11;
        public const int Ragdoll = 12;

        public const int MaskVehicles = 1 << Vehicles;
        public const int MaskCameraCollision = (1 << Default) | (1 << World);
        public const int MaskTrafficObstacles = (1 << Player) | (1 << Vehicles) | (1 << Pedestrians);
    }
}
