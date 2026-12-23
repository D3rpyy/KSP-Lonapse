// Finds the airfields on the home world: the space center, KSP's own airfields and the runways of Kerbal Konstructs.
// Kerbal Konstructs is read through reflection, there is no dependency. A base that is closed there has no tower.
#if !DC_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Lonapse
{
    public sealed class AirFieldFinder
    {
        const float Every = 30f;   // s, a base can be opened during a flight
        List<AirField> fields = new List<AirField>();
        float readAt = -1000f;
        bool konstructsFailed;
        string logged;

        public List<AirField> Fields(float clock)
        {
            if (clock - readAt < Every) return fields;
            readAt = clock;
            var found = new List<AirField>();
            CelestialBody home = FlightGlobals.GetHomeBody();
            SpaceCenter sc = SpaceCenter.Instance;
            if (home == null) return fields;
            // planet packs move the space center, KSP knows where it is
            if (sc != null) AirFields.Add(found, new AirField { Id = "ksc", Home = true, Lat = sc.Latitude, Lon = sc.Longitude }, home.Radius);
            try { Stock(found, home); } catch (Exception e) { Log.Exception("AirFieldFinder.Stock", e); }
            if (!konstructsFailed)
                try { Konstructs(found, home); }
                catch (Exception e) { konstructsFailed = true; Log.Warn("Kerbal Konstructs: its bases could not be read, they get no tower (" + e.Message + ")"); }
            fields = found;
            string names = string.Join(", ", found.ConvertAll(f => f.Home ? "space center" : f.Name ?? f.Id).ToArray());
            if (names != logged) { logged = names; Log.Info("Airfields with a tower: " + names); }
            return fields;
        }

        static void Stock(List<AirField> found, CelestialBody home)
        {
            PSystemSetup setup = PSystemSetup.Instance;
            if (setup != null && setup.LaunchSites != null)
                foreach (LaunchSite site in setup.LaunchSites)
                {
                    if (site == null || !AirFields.HasRunway(site.name) || !ReferenceEquals(site.Body, home)) continue;
                    double lat = double.NaN, lon = double.NaN;
                    LaunchSite.SpawnPoint p = site.spawnPoints != null && site.spawnPoints.Length > 0 ? site.spawnPoints[0] : null;
                    if (p != null && p.latlonaltSet) { lat = p.latitude; lon = p.longitude; }
                    else if (site.GetWorldPos() != null) { lat = home.GetLatitude(site.GetWorldPos().position); lon = home.GetLongitude(site.GetWorldPos().position); }
                    Put(found, Named(site.name, site.name), lat, lon, home);
                }
            // without Making History the old airfield on the island is scenery and no launch site
            if (home.pqsController == null) return;
            foreach (PQSCity city in home.pqsController.GetComponentsInChildren<PQSCity>(true))
            {
                if (city.name != "IslandAirfield") continue;
                double lat = home.GetLatitude(city.transform.position), lon = home.GetLongitude(city.transform.position);
                Put(found, Named("Island_Airfield", "Island_Airfield"), lat, lon, home);
            }
        }

        static void Konstructs(List<AirField> found, CelestialBody home)
        {
            Type manager = null;
            foreach (AssemblyLoader.LoadedAssembly la in AssemblyLoader.loadedAssemblies)
                if (la != null && la.assembly != null && la.assembly.GetName().Name == "KerbalKonstructs")
                    manager = la.assembly.GetType("KerbalKonstructs.Core.LaunchSiteManager", false);
            if (manager == null) return;
            FieldInfo all = manager.GetField("allLaunchSites", BindingFlags.Public | BindingFlags.Static);
            if (all == null) throw new MissingFieldException("allLaunchSites");
            var sites = all.GetValue(null) as System.Collections.IEnumerable;
            if (sites == null) return;
            foreach (object site in sites)
            {
                if (site == null) continue;
                Type t = site.GetType();
                string name = t.GetField("LaunchSiteName").GetValue(site) as string;
                if (string.IsNullOrEmpty(name) || !ReferenceEquals(t.GetField("body").GetValue(site), home)) continue;
                if (t.GetProperty("Category").GetValue(site, null) as string != "Runway" && !AirFields.HasRunway(name)) continue;
                bool open;
                try { open = (bool)t.GetProperty("isOpen").GetValue(site, null); }
                catch (TargetInvocationException) { continue; }   // a site without its building
                if (!open) continue;
                Put(found, Named("kk:" + name, name), (float)t.GetField("refLat").GetValue(site), (float)t.GetField("refLon").GetValue(site), home);
            }
        }

        static void Put(List<AirField> found, AirField f, double lat, double lon, CelestialBody home)
        {
            f.Lat = lat;
            f.Lon = lon;
            AirFields.Add(found, f, home.Radius);
        }

        static AirField Named(string id, string name)
        {
            // KSP has one name for these in every language
            if (id == "Island_Airfield") return new AirField { Id = id, Name = "Island", Spanish = "Isla" };
            if (id == "Desert_Airfield") return new AirField { Id = id, Name = "Dessert", Spanish = "Postre" };
            string say = AirFields.ShortName(name);
            if (say != null) say = RuntimeLines.VesselSpeakable(say);
            return new AirField { Id = id, Name = say, Spanish = say != null ? RuntimeSpeech.MarkRaw(RuntimeSpeech.Respell(say)) : null };
        }
    }
}
#endif
