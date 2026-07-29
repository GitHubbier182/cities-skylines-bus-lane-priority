using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using ICities;
using ScratchyBald.CitiesSkylines.UI;
using UnityEngine;

namespace BusLanePriority
{
    public class BusLanePriorityMod : IUserMod
    {
        public string Name => "Bus Lane Priority";
        public string Description => "Corrects the starter bus-lane road set so buses get true priority lanes.";
    }

    public class BusLanePriorityLoading : LoadingExtensionBase
    {
        private static readonly ReleaseNoticeContent ReleaseNotice = new ReleaseNoticeContent(
            "BusLanePriority.ShownReleaseNoticeId",
            "v1.0.4",
            "Bus Lane Priority 1.0.4",
            "Clearer update summaries",
            "Everything added since the released v1.0.3:",
            "BLP",
            new[]
            {
                "Update summaries now wait their turn and are marked as shown only after appearing on screen.",
                "General traffic lanes keep their original vehicle and service access while buses use the dedicated lanes."
            },
            true,
            string.Empty,
            null);

        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);

            if (mode != LoadMode.LoadGame && mode != LoadMode.NewGame)
                return;

            Debug.Log("[BusLanePriority] Enabled. Correcting bus-lane road profiles.");
            BusLanePriorityLaneMetadataTuner.Apply();
            OneTimeUpdateNoticePanel.ShowIfNeeded(UIView.GetAView(), ReleaseNotice);
        }

        public override void OnLevelUnloading()
        {
            base.OnLevelUnloading();

            BusLanePriorityLaneMetadataTuner.Restore();
            OneTimeUpdateNoticePanel.DestroyInstance();
            Debug.Log("[BusLanePriority] Disabled.");
        }
    }

    public static class BusLanePriorityLaneMetadataTuner
    {
        private const float MaxBoostedSpeed = 30f;
        private static readonly VehicleInfo.VehicleCategoryPart1 BusPriorityLaneCategories =
            VehicleInfo.VehicleCategoryPart1.Bus
            | VehicleInfo.VehicleCategoryPart1.Trolleybus;
        private static readonly NetInfo.LaneType VehiclePathLaneTypes =
            NetInfo.LaneType.Vehicle
            | NetInfo.LaneType.TransportVehicle;
        private static readonly VehicleInfo.VehicleType AverageSpeedVehicleTypes =
            VehicleInfo.VehicleType.Car
            | VehicleInfo.VehicleType.Tram
            | VehicleInfo.VehicleType.Trolleybus;
        private static readonly Dictionary<NetInfo, NetInfoState> OriginalNetStates = new Dictionary<NetInfo, NetInfoState>();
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

                    RememberState(info);

                    int prefabLaneCount = 0;
                    int prefabRestrictedLaneCount = 0;
                    for (int laneIndex = 0; laneIndex < info.m_lanes.Length; laneIndex++)
                    {
                        NetInfo.Lane lane = info.m_lanes[laneIndex];
                        if (lane == null)
                            continue;

                        if (BusLanePriorityLaneClassifier.IsBusPriorityLane(lane, info))
                        {
                            LaneState originalState = OriginalStates[lane];
                            float original = originalState.SpeedLimit;
                            lane.m_speedLimit = GetBoostedSpeedLimit(original, profile.BusLaneSpeedMultiplier);
                            lane.m_laneType = NetInfo.LaneType.TransportVehicle;
                            lane.m_vehicleType = VehicleInfo.VehicleType.Car;
                            lane.m_vehicleCategoryPart1 = BusPriorityLaneCategories;
                            lane.m_vehicleCategoryPart2 = VehicleInfo.VehicleCategoryPart2.None;
                            lane.m_stopType = VehicleInfo.VehicleType.Car;
                            lane.m_allowConnect = true;

                            tunedLanes++;
                            prefabLaneCount++;

                            continue;
                        }

                        if (!ShouldExcludeBusesFromGeneralLane(lane))
                            continue;

                        lane.m_vehicleCategoryPart1 &= ~BusPriorityLaneCategories;

                        restrictedGeneralLanes++;
                        prefabRestrictedLaneCount++;

                    }

                    if (prefabLaneCount > 0 || prefabRestrictedLaneCount > 0)
                    {
                        RefreshDerivedNetInfoState(info);
                        tunedPrefabs++;
                    }
                }

                Debug.Log("[BusLanePriority] Bus-lane road profile tuning complete. Tuned "
                          + tunedLanes + " bus lanes and restricted "
                          + restrictedGeneralLanes + " general lanes across "
                          + tunedPrefabs + " road prefabs.");

                _applied = true;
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

            foreach (KeyValuePair<NetInfo, NetInfoState> pair in OriginalNetStates)
            {
                if (pair.Key != null)
                    pair.Value.Restore(pair.Key);
            }

            if (OriginalNetStates.Count > 0)
                Debug.Log("[BusLanePriority] Restored " + OriginalNetStates.Count + " bus-lane prefab road states.");

            OriginalStates.Clear();
            OriginalNetStates.Clear();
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

            return BusLanePriorityLaneClassifier.HasBusPriorityCategory(part1);
        }

        private static bool HasBusPriorityLane(NetInfo info)
        {
            if (info == null || info.m_lanes == null)
                return false;

            for (int i = 0; i < info.m_lanes.Length; i++)
            {
                if (BusLanePriorityLaneClassifier.IsBusPriorityLane(info.m_lanes[i], info))
                    return true;
            }

            return false;
        }

        private static void RememberState(NetInfo info)
        {
            if (info == null)
                return;

            if (!OriginalNetStates.ContainsKey(info))
                OriginalNetStates[info] = new NetInfoState(info);

            if (info.m_lanes == null)
                return;

            for (int i = 0; i < info.m_lanes.Length; i++)
            {
                NetInfo.Lane lane = info.m_lanes[i];
                if (lane != null && !OriginalStates.ContainsKey(lane))
                    OriginalStates[lane] = new LaneState(lane);
            }
        }

        private static void RefreshDerivedNetInfoState(NetInfo info)
        {
            if (info == null || info.m_lanes == null)
                return;

            info.m_laneTypes = NetInfo.LaneType.None;
            info.m_vehicleTypes = VehicleInfo.VehicleType.None;
            info.m_vehicleCategories = VehicleInfo.VehicleCategory.None;
            info.m_publicTransportCategory = VehicleInfo.VehicleCategory.None;
            info.m_hasForwardVehicleLanes = false;
            info.m_hasBackwardVehicleLanes = false;
            info.m_forwardVehicleLaneCount = 0;
            info.m_backwardVehicleLaneCount = 0;
            info.m_hasParkingSpaces = false;
            info.m_hasPedestrianLanes = false;
            info.m_averageVehicleLaneSpeed = 0f;

            bool invertTraffic = IsTrafficInverted();
            float averageSpeed = 0f;
            int averageSpeedLaneCount = 0;

            for (int i = 0; i < info.m_lanes.Length; i++)
            {
                NetInfo.Lane lane = info.m_lanes[i];
                if (lane == null)
                    continue;

                info.m_laneTypes |= lane.m_laneType;
                if (lane.m_laneType == NetInfo.LaneType.Parking)
                    info.m_hasParkingSpaces = true;
                if (lane.m_laneType == NetInfo.LaneType.Pedestrian)
                    info.m_hasPedestrianLanes = true;

                if (!IsVehiclePathLane(lane))
                    continue;

                lane.m_finalDirection = invertTraffic
                    ? NetInfo.InvertDirection(lane.m_direction)
                    : lane.m_direction;
                info.m_vehicleTypes |= lane.m_vehicleType;

                VehicleInfo.VehicleCategory laneCategory = GetLaneVehicleCategory(lane);
                if (lane.m_vehicleType != VehicleInfo.VehicleType.None)
                    info.m_vehicleCategories |= laneCategory;

                AddPublicTransportCategories(info, lane, laneCategory);

                if ((lane.m_vehicleType & AverageSpeedVehicleTypes) != 0)
                {
                    averageSpeed += lane.m_speedLimit;
                    averageSpeedLaneCount++;
                }

                if ((lane.m_finalDirection & NetInfo.Direction.Forward) != 0)
                {
                    info.m_hasForwardVehicleLanes = true;
                    info.m_forwardVehicleLaneCount++;
                }

                if ((lane.m_finalDirection & NetInfo.Direction.Backward) != 0)
                {
                    info.m_hasBackwardVehicleLanes = true;
                    info.m_backwardVehicleLaneCount++;
                }
            }

            if (averageSpeedLaneCount > 0)
                info.m_averageVehicleLaneSpeed = averageSpeed / averageSpeedLaneCount;

            RefreshSortedAndSimilarLanes(info);
        }

        private static void AddPublicTransportCategories(NetInfo info, NetInfo.Lane lane, VehicleInfo.VehicleCategory laneCategory)
        {
            if ((lane.m_vehicleType & VehicleInfo.VehicleType.Tram) != 0)
                info.m_publicTransportCategory |= VehicleInfo.VehicleCategory.Tram;

            if ((lane.m_vehicleType & VehicleInfo.VehicleType.Trolleybus) != 0)
                info.m_publicTransportCategory |= VehicleInfo.VehicleCategory.Trolleybus;

            if (lane.m_laneType == NetInfo.LaneType.TransportVehicle
                && (lane.m_vehicleType & VehicleInfo.VehicleType.Car) != 0)
            {
                info.m_publicTransportCategory |= VehicleInfo.VehicleCategory.Bus;
                return;
            }

            if ((lane.m_vehicleType & VehicleInfo.VehicleType.Car) == 0)
                return;

            if ((laneCategory & VehicleInfo.VehicleCategory.Bus) == 0)
                return;

            if ((laneCategory & VehicleInfo.VehicleCategory.RegularRoadTransport) != 0)
                return;

            info.m_publicTransportCategory |= VehicleInfo.VehicleCategory.Bus;
        }

        private static void RefreshSortedAndSimilarLanes(NetInfo info)
        {
            NetInfo.Lane[] lanes = info.m_lanes;
            if (lanes == null)
                return;

            if (info.m_sortedLanes == null || info.m_sortedLanes.Length != lanes.Length)
                info.m_sortedLanes = new int[lanes.Length];

            for (int i = 0; i < lanes.Length; i++)
            {
                info.m_sortedLanes[i] = i;
                if (lanes[i] != null)
                {
                    lanes[i].m_similarLaneIndex = -1;
                    lanes[i].m_similarLaneCount = 1;
                }
            }

            for (int i = 1; i < info.m_sortedLanes.Length; i++)
            {
                int laneIndex = info.m_sortedLanes[i];
                NetInfo.Lane lane = lanes[laneIndex];
                float position = lane != null ? lane.m_position : 0f;
                int j = i - 1;
                while (j >= 0)
                {
                    int previousIndex = info.m_sortedLanes[j];
                    NetInfo.Lane previous = lanes[previousIndex];
                    float previousPosition = previous != null ? previous.m_position : 0f;
                    if (previousPosition <= position)
                        break;

                    info.m_sortedLanes[j + 1] = previousIndex;
                    j--;
                }

                info.m_sortedLanes[j + 1] = laneIndex;
            }

            for (int i = 0; i < info.m_sortedLanes.Length; i++)
            {
                NetInfo.Lane baseLane = lanes[info.m_sortedLanes[i]];
                if (baseLane == null || baseLane.m_similarLaneIndex >= 0)
                    continue;

                baseLane.m_similarLaneIndex = 0;
                int count = 1;

                for (int j = i + 1; j < info.m_sortedLanes.Length; j++)
                {
                    NetInfo.Lane otherLane = lanes[info.m_sortedLanes[j]];
                    if (otherLane == null || otherLane.m_similarLaneIndex >= 0 || !HaveSimilarLaneShape(baseLane, otherLane))
                        continue;

                    otherLane.m_similarLaneIndex = count;
                    count++;
                }

                baseLane.m_similarLaneCount = count;
                for (int j = i + 1; j < info.m_sortedLanes.Length; j++)
                {
                    NetInfo.Lane otherLane = lanes[info.m_sortedLanes[j]];
                    if (otherLane != null && otherLane.m_similarLaneIndex >= 0 && HaveSimilarLaneShape(baseLane, otherLane))
                        otherLane.m_similarLaneCount = count;
                }
            }
        }

        private static bool HaveSimilarLaneShape(NetInfo.Lane baseLane, NetInfo.Lane otherLane)
        {
            if (baseLane == null || otherLane == null)
                return false;

            if (baseLane.m_direction != otherLane.m_direction)
                return false;

            NetInfo.LaneType laneTypes = GetComparableLaneTypes(baseLane);
            if ((otherLane.m_laneType & laneTypes) == 0)
                return false;

            if (otherLane.m_vehicleType != baseLane.m_vehicleType
                && (otherLane.m_vehicleType & baseLane.m_vehicleType) == 0)
                return false;

            VehicleInfo.VehicleCategory baseCategory = GetLaneVehicleCategory(baseLane);
            VehicleInfo.VehicleCategory otherCategory = GetLaneVehicleCategory(otherLane);
            return otherCategory == baseCategory
                   || (otherCategory & baseCategory) != 0;
        }

        private static NetInfo.LaneType GetComparableLaneTypes(NetInfo.Lane lane)
        {
            if (IsVehiclePathLane(lane))
                return VehiclePathLaneTypes;

            return lane != null ? lane.m_laneType : NetInfo.LaneType.None;
        }

        private static bool IsVehiclePathLane(NetInfo.Lane lane)
        {
            return lane != null && (lane.m_laneType & VehiclePathLaneTypes) != 0;
        }

        private static VehicleInfo.VehicleCategory GetLaneVehicleCategory(NetInfo.Lane lane)
        {
            return VehicleInfo.GetCategory(lane.m_vehicleCategoryPart1, lane.m_vehicleCategoryPart2);
        }

        private static bool IsTrafficInverted()
        {
            SimulationManager simulationManager = SimulationManager.instance;
            return simulationManager != null
                   && simulationManager.m_metaData != null
                   && (int)simulationManager.m_metaData.m_invertTraffic == 2;
        }

        private struct NetInfoState
        {
            public readonly NetInfo.LaneType LaneTypes;
            public readonly VehicleInfo.VehicleType VehicleTypes;
            public readonly VehicleInfo.VehicleCategory VehicleCategories;
            public readonly VehicleInfo.VehicleCategory PublicTransportCategory;
            public readonly bool HasForwardVehicleLanes;
            public readonly bool HasBackwardVehicleLanes;
            public readonly int ForwardVehicleLaneCount;
            public readonly int BackwardVehicleLaneCount;
            public readonly bool HasParkingSpaces;
            public readonly bool HasPedestrianLanes;
            public readonly float AverageVehicleLaneSpeed;
            public readonly int[] SortedLanes;

            public NetInfoState(NetInfo info)
            {
                LaneTypes = info.m_laneTypes;
                VehicleTypes = info.m_vehicleTypes;
                VehicleCategories = info.m_vehicleCategories;
                PublicTransportCategory = info.m_publicTransportCategory;
                HasForwardVehicleLanes = info.m_hasForwardVehicleLanes;
                HasBackwardVehicleLanes = info.m_hasBackwardVehicleLanes;
                ForwardVehicleLaneCount = info.m_forwardVehicleLaneCount;
                BackwardVehicleLaneCount = info.m_backwardVehicleLaneCount;
                HasParkingSpaces = info.m_hasParkingSpaces;
                HasPedestrianLanes = info.m_hasPedestrianLanes;
                AverageVehicleLaneSpeed = info.m_averageVehicleLaneSpeed;
                SortedLanes = info.m_sortedLanes != null ? (int[])info.m_sortedLanes.Clone() : null;
            }

            public void Restore(NetInfo info)
            {
                info.m_laneTypes = LaneTypes;
                info.m_vehicleTypes = VehicleTypes;
                info.m_vehicleCategories = VehicleCategories;
                info.m_publicTransportCategory = PublicTransportCategory;
                info.m_hasForwardVehicleLanes = HasForwardVehicleLanes;
                info.m_hasBackwardVehicleLanes = HasBackwardVehicleLanes;
                info.m_forwardVehicleLaneCount = ForwardVehicleLaneCount;
                info.m_backwardVehicleLaneCount = BackwardVehicleLaneCount;
                info.m_hasParkingSpaces = HasParkingSpaces;
                info.m_hasPedestrianLanes = HasPedestrianLanes;
                info.m_averageVehicleLaneSpeed = AverageVehicleLaneSpeed;
                info.m_sortedLanes = SortedLanes != null ? (int[])SortedLanes.Clone() : null;
            }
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
            public readonly NetInfo.Direction FinalDirection;
            public readonly int SimilarLaneIndex;
            public readonly int SimilarLaneCount;

            public LaneState(NetInfo.Lane lane)
            {
                SpeedLimit = lane.m_speedLimit;
                LaneType = lane.m_laneType;
                VehicleType = lane.m_vehicleType;
                StopType = lane.m_stopType;
                CategoryPart1 = lane.m_vehicleCategoryPart1;
                CategoryPart2 = lane.m_vehicleCategoryPart2;
                AllowConnect = lane.m_allowConnect;
                FinalDirection = lane.m_finalDirection;
                SimilarLaneIndex = lane.m_similarLaneIndex;
                SimilarLaneCount = lane.m_similarLaneCount;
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
                lane.m_finalDirection = FinalDirection;
                lane.m_similarLaneIndex = SimilarLaneIndex;
                lane.m_similarLaneCount = SimilarLaneCount;
            }
        }
    }

    public static class BusLanePriorityRoadProfiles
    {
        public struct Profile
        {
            public readonly float BusLaneSpeedMultiplier;

            public Profile(float busLaneSpeedMultiplier)
            {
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
                profile = new Profile(1.35f);
                return true;
            }

            if (lower.Contains("large road with tree median and bus lanes")
                || lower.Contains("avenue large with buslanes grass"))
            {
                profile = new Profile(1.25f);
                return true;
            }

            if (lower.Contains("3 lane 1 way road with bus lane"))
            {
                profile = new Profile(1.35f);
                return true;
            }

            if (HasBusPriorityLane(info))
            {
                profile = new Profile(6f);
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
                if (BusLanePriorityLaneClassifier.IsBusPriorityLane(info.m_lanes[i], info))
                    return true;
            }

            return false;
        }
    }

    public static class BusLanePriorityLaneClassifier
    {
        private static readonly VehicleInfo.VehicleCategoryPart1 BusPriorityLaneCategories =
            VehicleInfo.VehicleCategoryPart1.Bus
            | VehicleInfo.VehicleCategoryPart1.Trolleybus;

        private static bool HasBusName(NetInfo info)
        {
            string name = info != null ? info.name : null;
            return !string.IsNullOrEmpty(name) && name.IndexOf("bus", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsBusPriorityLane(NetInfo.Lane lane, NetInfo info)
        {
            if (lane == null)
                return false;

            if (lane.m_vehicleType != VehicleInfo.VehicleType.Car)
                return false;

            bool busNamedRoad = HasBusName(info);
            bool transportLane = (lane.m_laneType & NetInfo.LaneType.PublicTransport) != 0
                                 || (lane.m_laneType & NetInfo.LaneType.TransportVehicle) != 0;

            if (busNamedRoad && transportLane)
                return true;

            VehicleInfo.VehicleCategoryPart1 part1 = lane.m_vehicleCategoryPart1;
            if (part1 != VehicleInfo.VehicleCategoryPart1.None
                && (part1 & ~BusPriorityLaneCategories) == VehicleInfo.VehicleCategoryPart1.None
                && lane.m_vehicleCategoryPart2 == VehicleInfo.VehicleCategoryPart2.None)
                return true;

            return false;
        }

        public static bool HasBusPriorityCategory(VehicleInfo.VehicleCategoryPart1 category)
        {
            return (category & VehicleInfo.VehicleCategoryPart1.Bus) != 0
                   || (category & VehicleInfo.VehicleCategoryPart1.Trolleybus) != 0;
        }

    }
}
