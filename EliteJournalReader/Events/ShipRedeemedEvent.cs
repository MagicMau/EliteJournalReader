namespace EliteJournalReader.Events
{
    public class ShipRedeemedEvent : JournalEvent<ShipRedeemedEvent.ShipRedeemedEventArgs>
    {
        public ShipRedeemedEvent() : base("ShipRedeemed") { }

        public class ShipRedeemedEventArgs : JournalEventArgs
        {
            public string ShipType { get; set; }
            public string ShipType_Localised { get; set; }
            public long NewShipID { get; set; }
        }
    }
}
