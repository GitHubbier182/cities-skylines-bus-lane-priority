using System;
using System.Collections.Generic;
using System.Reflection;
using ICities;
using UnityEngine;

namespace BusLanePriority
{
    internal static class BusLanePriorityFeatures
    {
        public static readonly bool ContinuousBusPathRefreshEnabled = true;
    }

    public class BusLanePriorityMod : IUserMod
    {
        public string Name => "Bus Lane Priority";
        public string Description => "Corrects the starter bus-lane road set so buses get true priority lanes.";
    }

    public class BusLanePriorityLoading : LoadingExtensionBase
    {
        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);

            if (mode != LoadMode.LoadGame && mode != LoadMode.NewGame)
                return;

            Debug.Log("[BusLanePriority] Enabled. Correcting starter bus-lane road profiles;"
                      + " continuousBusPathRefresh=" + BusLanePriorityFeatures.ContinuousBusPathRefreshEnabled
                      + ".");
            BusLanePriorityDiagnostics.LogLoadedBusLaneRoads();
            BusLanePriorityLaneMetadataTuner.Apply();
        }

        public override void OnLevelUnloading()
        {
            base.OnLevelUnloading();

            BusLanePriorityLaneMetadataTuner.Restore();
            BusLanePriorityVehicleRouting.Reset();
            BusLanePriorityDiagnostics.Reset();
            Debug.Log("[BusLanePriority] Disabled.");
        }
    }

    public static class BusLanePriorityLaneMetadataTuner
    {
        private const float MaxBoostedSpeed = 30f;
        private const int InitialPathRefreshPasses = 6;
        private static readonly VehicleInfo.VehicleCategoryPart1 GeneralRoadLaneCategories =
            VehicleInfo.VehicleCategoryPart1.PassengerCar
            | VehicleInfo.VehicleCategoryPart1.CargoTruck
            | VehicleInfo.VehicleCategoryPart1.Taxi;
        private static readonly Dictionary<NetInfo.Lane, LaneState> OriginalStates = new Dictionary<NetInfo.Lane, LaneState>();
        private static bool _applied;

        public static void Apply()
        {
            if (_applied)
                return;

            try
            {
                int tunedPrefabs = 0;
                int tunedLanes = 0;
                int restrictedGeneralLanes = 0;
                int loadedCount = PrefabCollection<NetInfo>.LoadedCount();

                for (uint i = 0; i < loadedCount; i++)
                {
                    NetInfo info = PrefabCollection<NetInfo>.GetLoaded(i);
                    if (info == null || info.m_lanes == null || info.m_netAI == null)
                        continue;

                    if (!(info.m_netAI is RoadBaseAI))
                        continue;

                    BusLanePriorityRoadProfiles.Profile profile;
                    if (!BusLanePriorityRoadProfiles.TryGetProfile(info, out profile))
                        continue;

                    if (!HasBusPriorityLane(info))
                        continue;

                    int prefabLaneCount = 0;
                    int prefabRestrictedLaneCount = 0;
                    for (int laneIndex = 0; laneIndex < info.m_lanes.Length; laneIndex++)
                    {
                        NetInfo.Lane lane = info.m_lanes[laneIndex];
                        if (lane == null)
                            continue;

                        if (BusLanePriorityDiagnostics.IsBusPriorityLane(lane, info))
                        {
                            if (!OriginalStates.ContainsKey(lane))
                                OriginalStates[lane] = new LaneState(lane);

                            LaneState originalState = OriginalStates[lane];
                            float original = originalState.SpeedLimit;
                            lane.m_speedLimit = GetBoostedSpeedLimit(original, profile.BusLaneSpeedMultiplier);
                            lane.m_laneType = NetInfo.LaneType.TransportVehicle;
                            lane.m_vehicleType = VehicleInfo.VehicleType.Car;
                            lane.m_vehicleCategoryPart1 = VehicleInfo.VehicleCategoryPart1.All;
                            lane.m_vehicleCategoryPart2 = VehicleInfo.VehicleCategoryPart2.None;
                            lane.m_stopType = VehicleInfo.VehicleType.Car;
                            lane.m_allowConnect = true;

                            tunedLanes++;
                            prefabLaneCount++;

                            Debug.Log("[BusLanePriority] Applied " + profile.Label + " profile: prefab=" + info.name
                                      + " lane=" + laneIndex
                                      + " speed " + original.ToString("0.00")
                                      + " -> " + lane.m_speedLimit.ToString("0.00")
                                      + " laneType " + originalState.LaneType
                                      + " -> " + lane.m_laneType
                                      + " category " + originalState.CategoryPart1
                                      + " -> " + lane.m_vehicleCategoryPart1
                                      + " allowConnect " + originalState.AllowConnect
                                      + " -> " + lane.m_allowConnect);
                            continue;
                        }

                        if (!ShouldExcludeBusesFromGeneralLane(lane))
                            continue;

                        if (!OriginalStates.ContainsKey(lane))
                            OriginalStates[lane] = new LaneState(lane);

                        LaneState generalOriginalState = OriginalStates[lane];
                        lane.m_vehicleType = VehicleInfo.VehicleType.Car;
                        lane.m_vehicleCategoryPart1 = GeneralRoadLaneCategories;
                        lane.m_vehicleCategoryPart2 = VehicleInfo.VehicleCategoryPart2.All;

                        restrictedGeneralLanes++;
                        prefabRestrictedLaneCount++;

                        Debug.Log("[BusLanePriority] Forced buses off general lane: prefab=" + info.name
                                  + " lane=" + laneIndex
                                  + " categoryPart1 " + generalOriginalState.CategoryPart1
                                  + " -> " + lane.m_vehicleCategoryPart1
                                  + " categoryPart2 " + generalOriginalState.CategoryPart2
                                  + " -> " + lane.m_vehicleCategoryPart2);
                    }

                    if (prefabLaneCount > 0 || prefabRestrictedLaneCount > 0)
                        tunedPrefabs++;
                }

                Debug.Log("[BusLanePriority] Bus-lane road profile tuning complete. Tuned "
                          + tunedLanes + " bus lanes and restricted "
                          + restrictedGeneralLanes + " general lanes across "
                          + tunedPrefabs + " road prefabs.");

                _applied = true;
                if (!BusLanePriorityFeatures.ContinuousBusPathRefreshEnabled
                    && (tunedLanes > 0 || restrictedGeneralLanes > 0))
                    BusLanePriorityVehicleRouting.ScheduleRefreshPasses(InitialPathRefreshPasses);
            }
            catch (Exception e)
            {
                Debug.LogError("[BusLanePriority] Bus-lane road profile tuning failed: " + e);
                Restore();
            }
        }

        public static void Restore()
        {
            foreach (KeyValuePair<NetInfo.Lane, LaneState> pair in OriginalStates)
            {
                if (pair.Key != null)
                    pair.Value.Restore(pair.Key);
            }

            if (OriginalStates.Count > 0)
                Debug.Log("[BusLanePriority] Restored " + OriginalStates.Count + " bus-lane prefab lane states.");

            OriginalStates.Clear();
            _applied = false;
        }

        private static float GetBoostedSpeedLimit(float original, float multiplier)
        {
            float boosted = original * multiplier;
            float cappedBoost = Mathf.Min(boosted, MaxBoostedSpeed);
            return Mathf.Max(original, cappedBoost);
        }

        private static bool ShouldExcludeBusesFromGeneralLane(NetInfo.Lane lane)
        {
            if (lane == null)
                return false;

            if ((lane.m_laneType & NetInfo.LaneType.Vehicle) == 0)
                return false;

            if ((lane.m_vehicleType & VehicleInfo.VehicleType.Car) == 0)
                return false;

            VehicleInfo.VehicleCategoryPart1 part1 = lane.m_vehicleCategoryPart1;
            if (part1 == VehicleInfo.VehicleCategoryPart1.All)
                return true;

            return BusLanePriorityDiagnostics.HasBusPriorityCategory(part1);
        }

        private static bool HasBusPriorityLane(NetInfo info)
        {
            if (info == null || info.m_lanes == null)
                return false;

            for (int i = 0; i < info.m_lanes.Length; i++)
            {
                if (BusLanePriorityDiagnostics.IsBusPriorityLane(info.m_lanes[i], info))
                    return true;
            }

            return false;
        }

        private struct LaneState
        {
            public readonly float SpeedLimit;
            public readonly NetInfo.LaneType LaneType;
            public readonly VehicleInfo.VehicleType VehicleType;
            public readonly VehicleInfo.VehicleType StopType;
            public readonly VehicleInfo.VehicleCategoryPart1 CategoryPart1;
            public readonly VehicleInfo.VehicleCategoryPart2 CategoryPart2;
            public readonly bool AllowConnect;

            public LaneState(NetInfo.Lane lane)
            {
                SpeedLimit = lane.m_speedLimit;
                LaneType = lane.m_laneType;
                VehicleType = lane.m_vehicleType;
                StopType = lane.m_stopType;
                CategoryPart1 = lane.m_vehicleCategoryPart1;
                CategoryPart2 = lane.m_vehicleCategoryPart2;
                AllowConnect = lane.m_allowConnect;
            }

            public void Restore(NetInfo.Lane lane)
            {
                lane.m_speedLimit = SpeedLimit;
                lane.m_laneType = LaneType;
                lane.m_vehicleType = VehicleType;
                lane.m_stopType = StopType;
                lane.m_vehicleCategoryPart1 = CategoryPart1;
                lane.m_vehicleCategoryPart2 = CategoryPart2;
                lane.m_allowConnect = AllowConnect;
            }
        }
    }

    public static class BusLanePriorityRoadProfiles
    {
        public struct Profile
        {
            public readonly string Label;
            public readonly float BusLaneSpeedMultiplier;

            public Profile(string label, float busLaneSpeedMultiplier)
            {
                Label = label;
                BusLaneSpeedMultiplier = busLaneSpeedMultiplier;
            }
        }

        public static bool TryGetProfile(NetInfo info, out Profile profile)
        {
            profile = new Profile();
            string name = info != null ? info.name : null;
            if (string.IsNullOrEmpty(name))
                return false;

            string lower = name.ToLowerInvariant();
            if (lower.Contains("small 4 lane road with bus lanes"))
            {
                profile = new Profile("APT Small Two-Way Bus Lane Road", 1.35f);
                return true;
            }

            if (lower.Contains("large road with tree median and bus lanes")
                || lower.Contains("avenue large with buslanes grass"))
            {
                profile = new Profile("APT Large Three-Lane Bus Avenue", 1.25f);
                return true;
            }

            if (lower.Contains("3 lane 1 way road with bus lane"))
            {
                profile = new Profile("APT One-Way Bus Lane Street", 1.35f);
                return true;
            }

            if (HasBusPriorityLane(info))
            {
                profile = new Profile("Generic Bus-Lane Road", 6f);
                return true;
            }

            return false;
        }

        private static bool HasBusPriorityLane(NetInfo info)
        {
            if (info == null || info.m_lanes == null)
                return false;

            for (int i = 0; i < info.m_lanes.Length; i++)
            {
                if (BusLanePriorityDiagnostics.IsBusPriorityLane(info.m_lanes[i], info))
                    return true;
            }

            return false;
        }
    }

    public class BusLanePriorityThreading : ThreadingExtensionBase
    {
        private const uint SampleIntervalFrames = 4096;
        private const uint RepathIntervalFrames = 1024;
        private uint _frame;
        private uint _repathFrame;

        public override void OnUpdate(float realTimeDelta, float simulationTimeDelta)
        {
            base.OnUpdate(realTimeDelta, simulationTimeDelta);

            if (BusLanePriorityFeatures.ContinuousBusPathRefreshEnabled
                || BusLanePriorityVehicleRouting.HasPendingRefreshes)
            {
                _repathFrame++;
                if (_repathFrame >= RepathIntervalFrames)
                {
                    _repathFrame = 0;
                    BusLanePriorityVehicleRouting.RefreshActiveBusPaths();
                }
            }

            _frame++;
            if (_frame < SampleIntervalFrames)
                return;

            _frame = 0;
            BusLanePriorityDiagnostics.LogActiveBusSample();
        }
    }

    public static class BusLanePriorityVehicleRouting
    {
        private const int MaxRefreshPerPass = 64;
        private const int MaxRefreshLogs = 8;
        private const int MaxVehicleCategoryLogs = 24;
        private static readonly Dictionary<Type, MethodInfo> StartPathFindMethods = new Dictionary<Type, MethodInfo>();
        private static int _remainingRefreshPasses;
        private static int _logCount;
        private static int _vehicleCategoryLogCount;

        public static bool HasPendingRefreshes
        {
            get { return _remainingRefreshPasses > 0; }
        }

        public static void ScheduleRefreshPasses(int passCount)
        {
            if (passCount <= 0)
                return;

            if (_remainingRefreshPasses < passCount)
                _remainingRefreshPasses = passCount;

            Debug.Log("[BusLanePriority] Scheduled " + _remainingRefreshPasses + " bounded active bus path refresh passes after bus-lane metadata tuning.");
        }

        public static void Reset()
        {
            _remainingRefreshPasses = 0;
            _logCount = 0;
            _vehicleCategoryLogCount = 0;
            StartPathFindMethods.Clear();
        }

        public static void RefreshActiveBusPaths()
        {
            if (!BusLanePriorityFeatures.ContinuousBusPathRefreshEnabled && _remainingRefreshPasses <= 0)
                return;

            if (_remainingRefreshPasses > 0)
                _remainingRefreshPasses--;

            try
            {
                VehicleManager vehicleManager = VehicleManager.instance;
                if (vehicleManager == null)
                    return;

                int refreshed = 0;

                for (ushort vehicleId = 1; vehicleId < vehicleManager.m_vehicles.m_size; vehicleId++)
                {
                    ref Vehicle vehicle = ref vehicleManager.m_vehicles.m_buffer[vehicleId];
                    if ((vehicle.m_flags & Vehicle.Flags.Created) == 0)
                        continue;

                    if (vehicle.m_transportLine == 0 || vehicle.m_targetBuilding == 0)
                        continue;

                    VehicleInfo info = vehicle.Info;
                    if (!IsSupportedBus(info))
                        continue;

                    LogBusVehicleCategory(info);

                    if ((vehicle.m_flags & (Vehicle.Flags.WaitingPath | Vehicle.Flags.WaitingLoading | Vehicle.Flags.Stopped)) != 0)
                        continue;

                    if (!StartPathFind(info.m_vehicleAI, vehicleId, ref vehicle))
                        continue;

                    refreshed++;
                    if (refreshed >= MaxRefreshPerPass)
                        break;
                }

                if (refreshed > 0 && _logCount < MaxRefreshLogs)
                {
                    _logCount++;
                    Debug.Log("[BusLanePriority] Refreshed active bus paths after bus-lane metadata tuning: " + refreshed + " buses.");
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[BusLanePriority] Active bus path refresh failed: " + e);
                _remainingRefreshPasses = 0;
            }
        }

        public static bool StartPathFind(VehicleAI ai, ushort vehicleId, ref Vehicle vehicle)
        {
            if (ai == null)
                return false;

            MethodInfo method = GetStartPathFindMethod(ai.GetType());
            if (method == null)
                return false;

            object[] args = new object[] { vehicleId, vehicle };
            object result = method.Invoke(ai, args);
            vehicle = (Vehicle)args[1];
            return result is bool && (bool)result;
        }

        public static bool IsSupportedBus(VehicleInfo info)
        {
            if (info == null)
                return false;

            if (info.m_vehicleAI is BusAI)
                return true;

            if (info.m_vehicleType == VehicleInfo.VehicleType.Car
                && (info.m_vehicleCategoryPart1 == VehicleInfo.VehicleCategoryPart1.Bus
                    || info.m_vehicleCategoryPart1 == VehicleInfo.VehicleCategoryPart1.All))
                return true;

            return (info.vehicleCategory & VehicleInfo.VehicleCategory.Bus) != 0;
        }

        private static void LogBusVehicleCategory(VehicleInfo info)
        {
            if (_vehicleCategoryLogCount >= MaxVehicleCategoryLogs || info == null)
                return;

            _vehicleCategoryLogCount++;
            Debug.Log("[BusLanePriority] Bus vehicle category sample: prefab=" + info.name
                      + " vehicleType=" + info.m_vehicleType
                      + " category=" + info.vehicleCategory
                      + " part1=" + info.m_vehicleCategoryPart1
                      + " part2=" + info.m_vehicleCategoryPart2
                      + " ai=" + (info.m_vehicleAI != null ? info.m_vehicleAI.GetType().FullName : "none"));
        }

        private static MethodInfo GetStartPathFindMethod(Type aiType)
        {
            MethodInfo method;
            if (StartPathFindMethods.TryGetValue(aiType, out method))
                return method;

            Type[] signature = new Type[] { typeof(ushort), typeof(Vehicle).MakeByRefType() };
            method = aiType.GetMethod("StartPathFind", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, signature, null);
            StartPathFindMethods[aiType] = method;
            return method;
        }
    }

    public static class BusLanePriorityDiagnostics
    {
        private const int MaxPrefabDetails = 80;
        private const int MaxBusSamples = 4;
        private static bool _loggedPrefabScan;
        private static int _busSampleLogs;

        public static void Reset()
        {
            _loggedPrefabScan = false;
            _busSampleLogs = 0;
        }

        public static void LogLoadedBusLaneRoads()
        {
            try
            {
                if (_loggedPrefabScan)
                    return;

                _loggedPrefabScan = true;

                int scanned = 0;
                int busLaneRoads = 0;
                int detailsLogged = 0;
                int loadedCount = PrefabCollection<NetInfo>.LoadedCount();

                for (uint i = 0; i < loadedCount; i++)
                {
                    NetInfo info = PrefabCollection<NetInfo>.GetLoaded(i);
                    if (info == null || info.m_lanes == null || info.m_netAI == null)
                        continue;

                    scanned++;
                    if (!(info.m_netAI is RoadBaseAI))
                        continue;

                    BusLanePriorityRoadProfiles.Profile profile;
                    bool managedProfile = BusLanePriorityRoadProfiles.TryGetProfile(info, out profile);
                    int busLaneCount = CountBusLanes(info);
                    bool nameSuggestsBus = HasBusName(info);
                    if (busLaneCount == 0 && !nameSuggestsBus && !managedProfile)
                        continue;

                    busLaneRoads++;
                    if (detailsLogged >= MaxPrefabDetails)
                        continue;

                    detailsLogged++;
                    Debug.Log("[BusLanePriority] Road prefab scan: " + info.name
                              + " lanes=" + info.m_lanes.Length
                              + " busLanes=" + busLaneCount
                              + " managedProfile=" + (managedProfile ? profile.Label : "none")
                              + " laneSummary=" + BuildLaneSummary(info));
                }

                Debug.Log("[BusLanePriority] Road prefab scan complete. Scanned " + scanned
                          + " road prefabs; found " + busLaneRoads
                          + " prefabs with bus/public-transport lanes or bus-like names.");
            }
            catch (Exception e)
            {
                Debug.LogError("[BusLanePriority] Road prefab diagnostic failed: " + e);
            }
        }

        public static void LogActiveBusSample()
        {
            if (_busSampleLogs >= MaxBusSamples)
                return;

            try
            {
                VehicleManager vehicleManager = VehicleManager.instance;
                if (vehicleManager == null)
                    return;

                int createdBuses = 0;
                int busesWithPath = 0;
                int parkedOrStopped = 0;

                for (ushort vehicleId = 1; vehicleId < vehicleManager.m_vehicles.m_size; vehicleId++)
                {
                    ref Vehicle vehicle = ref vehicleManager.m_vehicles.m_buffer[vehicleId];
                    if ((vehicle.m_flags & Vehicle.Flags.Created) == 0)
                        continue;

                    VehicleInfo info = vehicle.Info;
                    if (info == null || !(info.m_vehicleAI is BusAI))
                        continue;

                    createdBuses++;
                    if (vehicle.m_path != 0)
                    {
                        busesWithPath++;
                    }
                    else
                    {
                        parkedOrStopped++;
                    }
                }

                _busSampleLogs++;
                Debug.Log("[BusLanePriority] Active bus sample " + _busSampleLogs + "/" + MaxBusSamples
                          + ": createdBuses=" + createdBuses
                          + ", busesWithPath=" + busesWithPath
                          + ", withoutPath=" + parkedOrStopped
                          + ". Bus-lane road profile tuning is active.");
            }
            catch (Exception e)
            {
                Debug.LogError("[BusLanePriority] Active bus diagnostic failed: " + e);
            }
        }

        private static int CountBusLanes(NetInfo info)
        {
            int count = 0;
            for (int i = 0; i < info.m_lanes.Length; i++)
            {
                if (IsBusPriorityLane(info.m_lanes[i], info))
                    count++;
            }

            return count;
        }

        private static bool HasBusName(NetInfo info)
        {
            string name = info != null ? info.name : null;
            return !string.IsNullOrEmpty(name) && name.IndexOf("bus", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsBusPriorityLane(NetInfo.Lane lane, NetInfo info)
        {
            if (lane == null)
                return false;

            bool busNamedRoad = HasBusName(info);
            bool transportLane = (lane.m_laneType & NetInfo.LaneType.PublicTransport) != 0
                                 || (lane.m_laneType & NetInfo.LaneType.TransportVehicle) != 0;

            if (busNamedRoad && transportLane)
                return true;

            if (lane.m_vehicleCategoryPart1 == VehicleInfo.VehicleCategoryPart1.Bus
                || lane.m_vehicleCategoryPart1 == VehicleInfo.VehicleCategoryPart1.Trolleybus)
                return true;

            return false;
        }

        public static bool HasBusPriorityCategory(VehicleInfo.VehicleCategoryPart1 category)
        {
            return (category & VehicleInfo.VehicleCategoryPart1.Bus) != 0
                   || (category & VehicleInfo.VehicleCategoryPart1.Trolleybus) != 0;
        }

        private static string BuildLaneSummary(NetInfo info)
        {
            string summary = string.Empty;
            int max = Mathf.Min(info.m_lanes.Length, 12);
            for (int i = 0; i < max; i++)
            {
                NetInfo.Lane lane = info.m_lanes[i];
                if (lane == null)
                    continue;

                if (summary.Length > 0)
                    summary += " | ";

                summary += i
                           + ":" + lane.m_laneType
                           + "/" + lane.m_vehicleType
                           + "/" + lane.m_vehicleCategoryPart1
                           + "/" + lane.m_finalDirection;
            }

            if (info.m_lanes.Length > max)
                summary += " | ...";

            return summary;
        }
    }
}
