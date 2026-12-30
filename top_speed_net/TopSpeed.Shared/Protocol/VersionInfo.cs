namespace TopSpeed.Protocol
{
    // Edit release versioning values here (client/server app builds).
    public static class ReleaseVersionInfo
    {
        // Client release version used by updater checks and release packaging.
        public const ushort ClientYear = 2026;
        public const byte ClientMonth = 12;
        public const byte ClientDay = 30;
        public const byte ClientRevision = 1;

        // Server release version used by updater checks and packaging.
        public const ushort ServerYear = 2026;
        public const byte ServerMonth = 12;
        public const byte ServerDay = 30;
        public const byte ServerRevision = 1;
    }

    // Edit protocol compatibility values here (network handshake only).
    public static class ProtocolVersionInfo
    {
        // Packet envelope version (header byte).
        public const byte PacketVersion = 0x20;

        // Current protocol implementation version (year.month.day.revision).
        public const ushort CurrentYear = 2026;
        public const byte CurrentMonth = 8;
        public const byte CurrentDay = 29;
        public const byte CurrentRevision = 1;

        // Client supported protocol range (explicit values by design).
        public const ushort ClientMinYear = 2026;
        public const byte ClientMinMonth = 8;
        public const byte ClientMinDay = 29;
        public const byte ClientMinRevision = 1;
        public const ushort ClientMaxYear = 2026;
        public const byte ClientMaxMonth = 8;
        public const byte ClientMaxDay = 29;
        public const byte ClientMaxRevision = 1;

        // Server supported protocol range (explicit values by design).
        public const ushort ServerMinYear = 2026;
        public const byte ServerMinMonth = 8;
        public const byte ServerMinDay = 29;
        public const byte ServerMinRevision = 1;
        public const ushort ServerMaxYear = 2026;
        public const byte ServerMaxMonth = 8;
        public const byte ServerMaxDay = 29;
        public const byte ServerMaxRevision = 1;
    }
}
