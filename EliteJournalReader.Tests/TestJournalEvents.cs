using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using EliteJournalReader.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace EliteJournalReader.Tests
{
    [TestClass]
    [DoNotParallelize]
    [TestCategory("Journal Events")]
    public class TestJournalEvents
    {
        private FakeJournalWatcher watcher;
        private const string ShipyardRedeemJson = """{ "timestamp":"2026-10-11T21:00:14Z", "event":"ShipyardRedeem", "ShipType":"mediumtransport01", "ShipType_Localised":"Lynx Highliner", "BundleID":129043860, "MarketID":128035072 }""";
        private const string ShipRedeemedJson = """{ "timestamp":"2026-10-11T21:00:15Z", "event":"ShipRedeemed", "ShipType":"mediumtransport01", "ShipType_Localised":"Lynx Highliner", "NewShipID":50 }""";

        [TestInitialize]
        public void Initialize()
        {
            watcher = new FakeJournalWatcher();
            watcher.StartWatching();
        }

        [TestCleanup]
        public void CleanUp()
        {
            watcher.StopWatching();
            watcher = null;
        }

        [TestMethod]
        public void Test_ShipRedemptionEvents_MessageReceived()
        {
            string[] records = [ShipyardRedeemJson, ShipRedeemedJson];
            var received = new List<MessageReceivedEventArgs>();
            var typed = new List<JournalEventArgs>();
            EventHandler<MessageReceivedEventArgs> messageHandler = (_, args) => received.Add(args);
            EventHandler<ShipyardRedeemEvent.ShipyardRedeemEventArgs> redeemHandler = (_, args) => typed.Add(args);
            EventHandler<ShipRedeemedEvent.ShipRedeemedEventArgs> redeemedHandler = (_, args) => typed.Add(args);
            watcher.MessageReceived += messageHandler;
            watcher.GetEvent<ShipyardRedeemEvent>().Fired += redeemHandler;
            watcher.GetEvent<ShipRedeemedEvent>().Fired += redeemedHandler;
            try
            {
                foreach (string record in records)
                    watcher.FireFakeEvent(record);

                Assert.HasCount(2, received);
                Assert.HasCount(2, typed);
                Assert.AreEqual("ShipyardRedeem", received[0].EventType);
                Assert.AreEqual("ShipRedeemed", received[1].EventType);
                for (int i = 0; i < records.Length; i++)
                {
                    Assert.AreSame(typed[i], received[i].EventArgs);
                    Assert.AreEqual(records[i], received[i].Json);
                    Assert.AreEqual(DateTimeKind.Utc, received[i].Timestamp.Kind);
                    Assert.AreEqual(new DateTime(2026, 10, 11, 21, 0, 14 + i, DateTimeKind.Utc), received[i].Timestamp);
                    Assert.IsTrue(JToken.DeepEquals(JObject.Parse(records[i]), received[i].EventArgs.OriginalEvent));
                    Assert.IsTrue(JToken.DeepEquals(JObject.Parse(records[i]), received[i].JToken));
                }
                AssertShipyardRedeem(Assert.IsInstanceOfType<ShipyardRedeemEvent.ShipyardRedeemEventArgs>(typed[0]), 129043860, 128035072, "Lynx Highliner");
                AssertShipRedeemed(Assert.IsInstanceOfType<ShipRedeemedEvent.ShipRedeemedEventArgs>(typed[1]), 50, "Lynx Highliner");
            }
            finally
            {
                watcher.MessageReceived -= messageHandler;
                watcher.GetEvent<ShipyardRedeemEvent>().Fired -= redeemHandler;
                watcher.GetEvent<ShipRedeemedEvent>().Fired -= redeemedHandler;
            }
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Test_ShipyardRedeemEvent(bool largeIdsWithoutLocalisation)
        {
            var json = JObject.Parse(ShipyardRedeemJson);
            long bundleId = largeIdsWithoutLocalisation ? 4294967296 : 129043860;
            long marketId = largeIdsWithoutLocalisation ? 4294967297 : 128035072;
            json["BundleID"] = bundleId;
            json["MarketID"] = marketId;
            if (largeIdsWithoutLocalisation)
                json.Remove("ShipType_Localised");

            var args = Assert.IsInstanceOfType<ShipyardRedeemEvent.ShipyardRedeemEventArgs>(
                watcher.FireFakeEventAndReturn(json.ToString()));
            AssertShipyardRedeem(args, bundleId, marketId, largeIdsWithoutLocalisation ? null : "Lynx Highliner");
            Assert.AreEqual(new DateTime(2026, 10, 11, 21, 0, 14, DateTimeKind.Utc), args.Timestamp);
            Assert.AreEqual(DateTimeKind.Utc, args.Timestamp.Kind);
            Assert.IsTrue(JToken.DeepEquals(json, args.OriginalEvent));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Test_ShipRedeemedEvent(bool largeIdWithoutLocalisation)
        {
            var json = JObject.Parse(ShipRedeemedJson);
            long shipId = largeIdWithoutLocalisation ? 4294967296 : 50;
            json["NewShipID"] = shipId;
            if (largeIdWithoutLocalisation)
                json.Remove("ShipType_Localised");

            var args = Assert.IsInstanceOfType<ShipRedeemedEvent.ShipRedeemedEventArgs>(
                watcher.FireFakeEventAndReturn(json.ToString()));
            AssertShipRedeemed(args, shipId, largeIdWithoutLocalisation ? null : "Lynx Highliner");
            Assert.AreEqual(new DateTime(2026, 10, 11, 21, 0, 15, DateTimeKind.Utc), args.Timestamp);
            Assert.AreEqual(DateTimeKind.Utc, args.Timestamp.Kind);
            Assert.IsTrue(JToken.DeepEquals(json, args.OriginalEvent));
        }

        private static void AssertShipyardRedeem(ShipyardRedeemEvent.ShipyardRedeemEventArgs args, long bundleId, long marketId, string localised)
        {
            Assert.AreEqual("mediumtransport01", args.ShipType);
            Assert.AreEqual(localised, args.ShipType_Localised);
            Assert.AreEqual(bundleId, args.BundleID);
            Assert.AreEqual(marketId, args.MarketID);
        }

        private static void AssertShipRedeemed(ShipRedeemedEvent.ShipRedeemedEventArgs args, long shipId, string localised)
        {
            Assert.AreEqual("mediumtransport01", args.ShipType);
            Assert.AreEqual(localised, args.ShipType_Localised);
            Assert.AreEqual(shipId, args.NewShipID);
        }

        [TestMethod]
        public void Test_ShipRedemptionEvents_WarningsAndSwapOrdering()
        {
            using var output = new StringWriter();
            using var listener = new TextWriterTraceListener(output);
            var received = new List<string>();
            int swaps = 0;
            int purchases = 0;
            EventHandler<MessageReceivedEventArgs> messageHandler = (_, args) => received.Add(args.EventType);
            EventHandler<ShipyardSwapEvent.ShipyardSwapEventArgs> swapHandler = (_, _) => swaps++;
            EventHandler<ShipyardBuyEvent.ShipyardBuyEventArgs> buyHandler = (_, _) => purchases++;
            EventHandler<ShipyardNewEvent.ShipyardNewEventArgs> newHandler = (_, _) => purchases++;
            watcher.MessageReceived += messageHandler;
            watcher.GetEvent<ShipyardSwapEvent>().Fired += swapHandler;
            watcher.GetEvent<ShipyardBuyEvent>().Fired += buyHandler;
            watcher.GetEvent<ShipyardNewEvent>().Fired += newHandler;
            Trace.Listeners.Add(listener);
            try
            {
                watcher.FireFakeEvent(ShipyardRedeemJson);
                watcher.FireFakeEvent(ShipRedeemedJson);
                Assert.AreEqual(0, swaps);
                Assert.AreEqual(0, purchases);
                watcher.FireFakeEvent("""{ "timestamp":"2026-10-11T21:00:27Z", "event":"ShipyardSwap", "ShipType":"mediumtransport01", "ShipType_Localised":"Lynx Highliner", "ShipID":50, "StoreOldShip":"Krait_MkII", "StoreShipID":6, "MarketID":128035072 }""");
                Assert.AreEqual(1, swaps);
                Assert.AreEqual(0, purchases);
                CollectionAssert.AreEqual(new[] { "ShipyardRedeem", "ShipRedeemed", "ShipyardSwap" }, received);
                Trace.Flush();
                Assert.IsFalse(output.ToString().Contains("No event handler registered", StringComparison.Ordinal));

                const string unknownJson = """{ "timestamp":"2026-10-11T21:00:28Z", "event":"UnknownRedemptionRegressionFixture" }""";
                Assert.IsNull(watcher.FireFakeEventAndReturn(unknownJson));
                watcher.FireFakeEvent(unknownJson);
                Assert.HasCount(3, received);
                Trace.Flush();
                Assert.IsTrue(output.ToString().Contains("No event handler registered for journal event of type: UnknownRedemptionRegressionFixture", StringComparison.Ordinal));
            }
            finally
            {
                Trace.Listeners.Remove(listener);
                watcher.MessageReceived -= messageHandler;
                watcher.GetEvent<ShipyardSwapEvent>().Fired -= swapHandler;
                watcher.GetEvent<ShipyardBuyEvent>().Fired -= buyHandler;
                watcher.GetEvent<ShipyardNewEvent>().Fired -= newHandler;
            }
        }

        [TestMethod]
        public void Test_FileheaderEvent()
        {
            //{ "timestamp":"2017-12-30T13:36:28Z", "event":"Fileheader", "part":1, "language":"English\\UK", "gameversion":"2.4", "build":"r160439/r0 " }
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2017-12-30T13:36:28Z"", ""event"":""Fileheader"", ""part"":1, ""language"":""English\\UK"", ""gameversion"":""2.4"", ""build"":""r160439/r0 "" }");
            var fe = returned as FileheaderEvent.FileheaderEventArgs;
            Assert.IsNotNull(fe);
            Assert.AreEqual("English\\UK", fe.Language);
        }

        [TestMethod]
        public void Test_DiedEvent_Single()
        {
            //{ "timestamp":"2016-12-05T19:14:42Z", "event":"Died", "KillerName":"Wightman", "KillerShip":"diamondback", "KillerRank":"Expert" }
            var returnedSingle = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2016-12-05T19:14:42Z"", ""event"":""Died"", ""KillerName"":""Wightman"", ""KillerShip"":""diamondback"", ""KillerRank"":""Expert"" }");
            var diedSingle = returnedSingle as DiedEvent.DiedEventArgs;
            Assert.IsNotNull(diedSingle);
            Assert.HasCount(1, diedSingle.Killers);
            Assert.AreEqual("Wightman", diedSingle.Killers[0].Name);
        }

        [TestMethod]
        public void Test_DiedEvent_Wing()
        {
            //{ "timestamp":"2016-12-14T21:55:24Z", "event":"Died", "Killers":[ { "Name":"Cmdr Ekol Tieja", "Ship":"federation_gunship", "Rank":"Elite" }, { "Name":"Cmdr Yellowboze", "Ship":"federation_gunship", "Rank":"Novice" } ] }
            var returnedWing = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2016-12-14T21:55:24Z"", ""event"":""Died"", ""Killers"" :[ { ""Name"":""Cmdr Ekol Tieja"", ""Ship"":""federation_gunship"", ""Rank"":""Elite"" }, { ""Name"":""Cmdr Yellowboze"", ""Ship"":""federation_gunship"", ""Rank"":""Novice"" } ] }");
            var diedWing = returnedWing as DiedEvent.DiedEventArgs;
            Assert.IsNotNull(diedWing);
            Assert.HasCount(2, diedWing.Killers);
            Assert.AreEqual("Cmdr Ekol Tieja", diedWing.Killers[0].Name);
            Assert.AreEqual("Cmdr Yellowboze", diedWing.Killers[1].Name);
        }

        [TestMethod]
        public void Test_NavRoute()
        {
            var returnedRoute = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2020-04-27T08:02:52Z"", ""event"":""NavRoute"", ""Route"" :[ 
                { ""StarSystem"":""i Bootis"", ""SystemAddress"":1281787693419, ""StarPos"" :[-22.37500,34.84375,4.00000], ""StarClass"":""G"" }, 
                { ""StarSystem"":""Acihaut"", ""SystemAddress"":11665802405289, ""StarPos"" :[-18.50000,25.28125,-4.00000], ""StarClass"":""M"" }, 
                { ""StarSystem"":""LHS 455"", ""SystemAddress"":3686969379179, ""StarPos"" :[-16.90625,10.21875,-3.43750], ""StarClass"":""DQ"" }, 
                { ""StarSystem"":""SPF-LF 1"", ""SystemAddress"":22661187052961, ""StarPos"" :[2.90625,6.31250,-9.56250], ""StarClass"":""M"" }, 
                { ""StarSystem"":""Luyten's Star"", ""SystemAddress"":7268024264097, ""StarPos"" :[6.56250,2.34375,-10.25000], ""StarClass"":""M"" }] }
                ");
            var navRoute = returnedRoute as NavRouteEvent.NavRouteEventArgs;
            Assert.IsNotNull(navRoute);
            Assert.HasCount(5, navRoute.Route);
            Assert.AreEqual("i Bootis", navRoute.Route[0].StarSystem);
            Assert.AreEqual("DQ", navRoute.Route[2].StarClass);
            Assert.AreEqual(-10.25m, navRoute.Route[4].StarPos.Z);
        }

        [TestMethod]
        public void Test_FSDJumpEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2017-09-25T12:03:06Z"", ""event"":""FSDJump"", ""StarSystem"":""Eranin"", ""SystemAddress"":2832631632594, ""StarPos"":[-22.375,34.844,4.000], ""Body"":""Eranin"", ""BodyID"":0, ""BodyType"":""Star"", ""JumpDist"":12.495, ""FuelUsed"":0.4, ""FuelLevel"":15.6, ""SystemAllegiance"":""Independent"", ""SystemEconomy"":""$economy_Agri;"", ""SystemEconomy_Localised"":""Agriculture"", ""SystemGovernment"":""$government_Democracy;"", ""SystemGovernment_Localised"":""Democracy"", ""SystemSecurity"":""$SYSTEM_SECURITY_medium;"", ""SystemSecurity_Localised"":""Medium Security"", ""Population"":450000 }");
            var fsdJump = returned as FSDJumpEvent.FSDJumpEventArgs;
            Assert.IsNotNull(fsdJump);
            Assert.AreEqual("Eranin", fsdJump.StarSystem);
            Assert.AreEqual(12.495, fsdJump.JumpDist, 0.001);
            Assert.AreEqual(15.6, fsdJump.FuelLevel, 0.001);
        }

        [TestMethod]
        public void Test_LocationEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2017-09-25T12:00:00Z"", ""event"":""Location"", ""StarSystem"":""Shinrarta Dezhra"", ""SystemAddress"":3932277478106, ""StarPos"":[55.719,17.594,27.156], ""Body"":""Shinrarta Dezhra A"", ""BodyID"":1, ""BodyType"":""Star"", ""Docked"":true, ""StationName"":""Jameson Memorial"", ""StationName_Localised"":""Jameson Memorial Localized"", ""StationType"":""Orbis"", ""MarketID"":128666762, ""SystemAllegiance"":""Independent"", ""SystemEconomy"":""$economy_HighTech;"", ""SystemEconomy_Localised"":""High Tech"", ""SystemGovernment"":""$government_Democracy;"", ""SystemGovernment_Localised"":""Democracy"", ""SystemSecurity"":""$SYSTEM_SECURITY_high;"", ""SystemSecurity_Localised"":""High Security"", ""Population"":85206935 }");
            var location = returned as LocationEvent.LocationEventArgs;
            Assert.IsNotNull(location);
            Assert.AreEqual("Shinrarta Dezhra", location.StarSystem);
            Assert.IsTrue(location.Docked);
            Assert.AreEqual("Jameson Memorial", location.StationName);
            Assert.AreEqual("Jameson Memorial Localized", location.StationName_Localised);
        }

        [TestMethod]
        public void Test_DockedEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2017-10-02T10:37:58Z"", ""event"":""Docked"", ""StationName"":""Jameson Memorial"", ""StationName_Localised"":""Jameson Memorial Localized"", ""StationType"":""Orbis"", ""StarSystem"":""Shinrarta Dezhra"", ""SystemAddress"":3932277478106, ""MarketID"":128666762, ""StationFaction"":{ ""Name"":""The Pilots Federation"" }, ""StationGovernment"":""$government_Democracy;"", ""StationGovernment_Localised"":""Democracy"", ""StationAllegiance"":""PilotsFederation"", ""StationServices"":[""dock"",""autodock"",""commodities"",""contacts""], ""StationEconomy"":""$economy_HighTech;"", ""StationEconomy_Localised"":""High Tech"", ""DistFromStarLS"":325.1 }");
            var docked = returned as DockedEvent.DockedEventArgs;
            Assert.IsNotNull(docked);
            Assert.AreEqual("Jameson Memorial", docked.StationName);
            Assert.AreEqual("Jameson Memorial Localized", docked.StationName_Localised);
            Assert.AreEqual("Shinrarta Dezhra", docked.StarSystem);
            Assert.AreEqual("Orbis", docked.StationType);
        }

        [TestMethod]
        public void Test_LoadGameEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2017-10-02T10:37:00Z"", ""event"":""LoadGame"", ""Commander"":""HRC1"", ""FID"":""F1234567"", ""Horizons"":true, ""Odyssey"":false, ""Ship"":""CobraMkIII"", ""Ship_Localised"":""Cobra Mk. III"", ""ShipID"":1, ""ShipName"":""Ouroboros"", ""ShipIdent"":""HR-01C"", ""FuelLevel"":16.0, ""FuelCapacity"":16.0, ""GameMode"":""Solo"", ""Credits"":600303, ""Loan"":0 }");
            var loadGame = returned as LoadGameEvent.LoadGameEventArgs;
            Assert.IsNotNull(loadGame);
            Assert.AreEqual("HRC1", loadGame.Commander);
            Assert.AreEqual("CobraMkIII", loadGame.Ship);
            Assert.AreEqual(600303L, loadGame.Credits);
        }

        [TestMethod]
        public void Test_GameModeChangeEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2026-09-02T11:37:37Z"", ""event"":""GameModeChange"", ""GameMode"":""MainGame"" }");
            var gameModeChange = returned as GameModeChangeEvent.GameModeChangeEventArgs;

            Assert.IsNotNull(gameModeChange);
            Assert.AreEqual("MainGame", gameModeChange.GameMode);
        }

        [TestMethod]
        public void Test_GameModeChangeEvent_PreservesUnknownValue()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2026-09-02T11:37:37Z"", ""event"":""GameModeChange"", ""GameMode"":""FutureLifecycleMode_9000"" }");
            var gameModeChange = returned as GameModeChangeEvent.GameModeChangeEventArgs;

            Assert.IsNotNull(gameModeChange);
            Assert.AreEqual("FutureLifecycleMode_9000", gameModeChange.GameMode);
        }

        [TestMethod]
        public void Test_LaunchVesselEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2026-09-02T11:49:38Z"", ""event"":""LaunchVessel"", ""VesselType"":""lander01"", ""VesselType_Localised"":""Nomad"", ""Loadout"":""base"", ""ID"":98, ""PlayerControlled"":true }");
            var launchVessel = returned as LaunchVesselEvent.LaunchVesselEventArgs;

            Assert.IsNotNull(launchVessel);
            Assert.AreEqual("lander01", launchVessel.VesselType);
            Assert.AreEqual("Nomad", launchVessel.VesselType_Localised);
            Assert.AreEqual("base", launchVessel.Loadout);
            Assert.AreEqual(98L, launchVessel.ID);
            Assert.IsTrue(launchVessel.PlayerControlled);
        }

        [TestMethod]
        public void Test_BountyEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2017-10-02T10:45:00Z"", ""event"":""Bounty"", ""Rewards"":[ { ""Faction"":""Eranin People's Party"", ""Reward"":2415 } ], ""Target"":""Sidewinder"", ""TotalReward"":2415, ""VictimFaction"":""Eranin People's Party"" }");
            var bounty = returned as BountyEvent.BountyEventArgs;
            Assert.IsNotNull(bounty);
            Assert.AreEqual("Eranin People's Party", bounty.VictimFaction);
            Assert.AreEqual(2415, bounty.TotalReward);
            Assert.HasCount(1, bounty.Rewards);
        }

        [TestMethod]
        public void Test_CarrierJumpEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2025-03-19T19:03:12Z"", ""event"":""CarrierJump"", ""Docked"":true, ""StationName"":""V1B-WQB"", ""StationName_Localised"":""Carrier Localized"", ""StationType"":""FleetCarrier"", ""MarketID"":3705689344, ""StarSystem"":""HR 3635"", ""SystemAddress"":1694121347427, ""StarPos"":[64.0625,75.34375,-79.59375], ""SystemAllegiance"":""Alliance"", ""Taxi"":false, ""Multicrew"":false, ""Factions"":[{""Name"":""Flat Galaxy Society"",""FactionState"":""None"",""Government"":""Democracy"",""Influence"":0.698712,""Allegiance"":""Alliance"",""Happiness"":""$Faction_HappinessBand2;"",""Happiness_Localised"":""Happy"",""MyReputation"":100.0}] }");
            var carrierJump = returned as CarrierJumpEvent.CarrierJumpEventArgs;
            Assert.IsNotNull(carrierJump);
            Assert.AreEqual("HR 3635", carrierJump.StarSystem);
            Assert.IsTrue(carrierJump.Docked);
            Assert.AreEqual("V1B-WQB", carrierJump.StationName);
            Assert.AreEqual("Carrier Localized", carrierJump.StationName_Localised);
            Assert.HasCount(1, carrierJump.Factions);
            Assert.AreEqual("Flat Galaxy Society", carrierJump.Factions[0].Name);
        }

        [TestMethod]
        public void Test_StationNamePropertiesHaveLocalizedCompanions()
        {
            var stationNameArgsTypes = typeof(JournalEvent).Assembly.GetTypes()
                .Where(type => typeof(JournalEventArgs).IsAssignableFrom(type) && !type.IsAbstract)
                .Where(type => type.GetProperty("StationName", BindingFlags.Public | BindingFlags.Instance) != null)
                .ToList();

            Assert.IsNotEmpty(stationNameArgsTypes);

            foreach (var type in stationNameArgsTypes)
            {
                var stationNameProperty = type.GetProperty("StationName", BindingFlags.Public | BindingFlags.Instance);
                var localizedProperty = type.GetProperty("StationName_Localised", BindingFlags.Public | BindingFlags.Instance);

                Assert.AreEqual(typeof(string), stationNameProperty.PropertyType, $"{type.FullName}.StationName must be a string.");
                Assert.IsNotNull(localizedProperty, $"{type.FullName} is missing StationName_Localised.");
                Assert.AreEqual(typeof(string), localizedProperty.PropertyType, $"{type.FullName}.StationName_Localised must be a string.");
            }
        }

        [TestMethod]
        public void Test_EngineerProgressEvent_Single()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2024-01-01T00:00:00Z"", ""event"":""EngineerProgress"", ""Engineer"":""Felicity Farseer"", ""EngineerID"":300100, ""Progress"":""Unlocked"", ""Rank"":5 }");
            var ep = returned as EngineerProgressEvent.EngineerProgressEventArgs;
            Assert.IsNotNull(ep);
            Assert.AreEqual("Felicity Farseer", ep.Engineer);
            Assert.AreEqual(5, ep.Rank);
            Assert.AreEqual("Unlocked", ep.Progress);
        }

        [TestMethod]
        public void Test_EngineerProgressEvent_List()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2024-01-01T00:00:00Z"", ""event"":""EngineerProgress"", ""Engineers"":[{""Engineer"":""Felicity Farseer"",""EngineerID"":300100,""Progress"":""Unlocked"",""Rank"":5},{""Engineer"":""The Dweller"",""EngineerID"":300180,""Progress"":""Known""}] }");
            var ep = returned as EngineerProgressEvent.EngineerProgressEventArgs;
            Assert.IsNotNull(ep);
            Assert.HasCount(2, ep.Engineers);
            Assert.AreEqual("Felicity Farseer", ep.Engineers[0].Engineer);
            Assert.AreEqual("The Dweller", ep.Engineers[1].Engineer);
        }

        [TestMethod]
        public void Test_LoadoutEvent()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2024-01-01T00:00:00Z"", ""event"":""Loadout"", ""Ship"":""CobraMkIII"", ""ShipID"":1, ""ShipName"":""Cobra"", ""ShipIdent"":""CB-01"", ""HullValue"":0, ""ModulesValue"":0, ""HullHealth"":1.0, ""UnladenMass"":100.0, ""FuelCapacity"":{""Main"":16.0,""Reserve"":0.41}, ""CargoCapacity"":0, ""MaxJumpRange"":25.53, ""Rebuy"":0, ""Modules"":[{""Slot"":""Armour"",""Item"":""CobraMkIII_Armour_Grade1"",""On"":true,""Priority"":1,""Health"":1.0,""Value"":0}] }");
            var loadout = returned as LoadoutEvent.LoadoutEventArgs;
            Assert.IsNotNull(loadout);
            Assert.AreEqual("CobraMkIII", loadout.Ship);
            Assert.AreEqual(25.53, loadout.MaxJumpRange, 0.001);
            Assert.HasCount(1, loadout.Modules);
            Assert.AreEqual("Armour", loadout.Modules[0].Slot);
        }

        [TestMethod]
        public void Test_LoadoutEvent_EngineeringDamageLabels_WithDollarPrefix_Parse()
        {
            var returned = watcher.FireFakeEventAndReturn(@"{ ""timestamp"":""2026-07-02T15:06:13Z"", ""event"":""Loadout"", ""Ship"":""asp"", ""ShipID"":2, ""ShipName"":""wild yonder"", ""ShipIdent"":""mauxpl"", ""HullValue"":4908528, ""ModulesValue"":20012586, ""HullHealth"":1.0, ""UnladenMass"":439.116699, ""CargoCapacity"":64, ""MaxJumpRange"":40.212559, ""FuelCapacity"":{ ""Main"":32.0, ""Reserve"":0.63 }, ""Rebuy"":1246057, ""Modules"":[{ ""Slot"":""MediumHardpoint1"", ""Item"":""hpt_multicannon_gimbal_medium"", ""On"":true, ""Priority"":0, ""Health"":1.0, ""Value"":48450, ""Engineering"":{ ""Engineer"":""Tod 'The Blaster' McQuinn"", ""EngineerID"":300260, ""BlueprintID"":128673513, ""BlueprintName"":""Weapon_ShortRange"", ""Level"":4, ""Quality"":0.6, ""Modifiers"":[ { ""Label"":""$Kinetic;"", ""Label_Localised"":""Kinetic"", ""Value"":0.0, ""OriginalValue"":100.0, ""LessIsGood"":0 }, { ""Label"":""$Thermic;"", ""Label_Localised"":""Thermal"", ""Value"":100.0, ""OriginalValue"":0.0, ""LessIsGood"":0 } ] } }] }");

            var loadout = returned as LoadoutEvent.LoadoutEventArgs;
            Assert.IsNotNull(loadout);
            Assert.HasCount(1, loadout.Modules);
            Assert.IsNotNull(loadout.Modules[0].Engineering);
            Assert.HasCount(2, loadout.Modules[0].Engineering.Modifiers);
            Assert.AreEqual(ModuleAttribute.Kinetic, loadout.Modules[0].Engineering.Modifiers[0].Label);
            Assert.AreEqual(ModuleAttribute.Thermic, loadout.Modules[0].Engineering.Modifiers[1].Label);
        }

        [TestMethod]
        public void Test_AllEvents_CanFireWithMinimalJson()
        {
            var journalEventType = typeof(JournalEvent);
            var eventTypes = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => a.GetTypes())
                .Where(t => !t.IsAbstract && !t.IsGenericType && journalEventType.IsAssignableFrom(t));

            foreach (var type in eventTypes)
            {
                var instance = (JournalEvent)Activator.CreateInstance(type);
                foreach (var eventName in instance.EventNames)
                {
                    var json = $@"{{ ""timestamp"": ""2024-01-01T00:00:00Z"", ""event"": ""{eventName}"" }}";
                    var result = watcher.FireFakeEventAndReturn(json);
                    Assert.IsNotNull(result, $"Event '{eventName}' returned null — may not be registered");
                    Assert.AreNotEqual(default(DateTime), result.Timestamp, $"Event '{eventName}' has default Timestamp");
                }
            }
        }
    }
}
