using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace ARCWT.App
{
    /// <summary>
    /// What the XR stack is actually doing right now, as opposed to what the project asked for.
    ///
    /// Everything here is read by reflection on purpose: this assembly declares no XR package
    /// or XR module references, which is what keeps XR out of the teaching side of the project.
    /// Every probe is failure-tolerant - a missing type or a renamed member degrades to
    /// "unknown", never to an exception.
    /// </summary>
    public readonly struct XrRuntimeStatus
    {
        public bool ManagementPresent { get; }
        public bool ManagerPresent { get; }
        public bool AutomaticLoading { get; }
        public bool InitializationComplete { get; }

        /// <summary>Short name of the active XR loader, or null when none is running.</summary>
        public string ActiveLoaderName { get; }

        public int DisplayCount { get; }
        public bool DisplayRunning { get; }
        public string LoadedDeviceName { get; }
        public bool XrSettingsEnabled { get; }

        public XrRuntimeStatus(bool managementPresent, bool managerPresent, bool automaticLoading,
            bool initializationComplete, string activeLoaderName, int displayCount,
            bool displayRunning, string loadedDeviceName, bool xrSettingsEnabled)
        {
            ManagementPresent = managementPresent;
            ManagerPresent = managerPresent;
            AutomaticLoading = automaticLoading;
            InitializationComplete = initializationComplete;
            ActiveLoaderName = activeLoaderName;
            DisplayCount = displayCount;
            DisplayRunning = displayRunning;
            LoadedDeviceName = loadedDeviceName;
            XrSettingsEnabled = xrSettingsEnabled;
        }

        /// <summary>A loader is running AND a display subsystem is actually running.</summary>
        public bool IsRunning => !string.IsNullOrEmpty(ActiveLoaderName) && DisplayRunning;

        /// <summary>Something is underway but not finished - worth waiting a moment for.</summary>
        public bool IsStarting => !IsRunning &&
                                  (!string.IsNullOrEmpty(ActiveLoaderName) || DisplayCount > 0);

        public string LoaderLabel => string.IsNullOrEmpty(ActiveLoaderName) ? "none" : ActiveLoaderName;
        public string DisplayLabel => DisplayCount == 0
            ? "no subsystem"
            : (DisplayRunning ? "running" : "not running");
    }

    public static class XrRuntimeProbe
    {
        public static XrRuntimeStatus Query()
        {
            bool managementPresent = false, managerPresent = false;
            bool automaticLoading = false, initializationComplete = false;
            string activeLoaderName = null;

            try
            {
                var generalType = FindType("UnityEngine.XR.Management.XRGeneralSettings");
                if (generalType != null)
                {
                    managementPresent = true;
                    var instance = generalType
                        .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                        ?.GetValue(null);

                    var manager = instance == null
                        ? null
                        : generalType.GetProperty("Manager", BindingFlags.Public | BindingFlags.Instance)
                                     ?.GetValue(instance);

                    if (manager != null)
                    {
                        managerPresent = true;
                        var managerType = manager.GetType();

                        automaticLoading = ReadBool(managerType, manager, "automaticLoading");
                        initializationComplete = ReadBool(managerType, manager, "isInitializationComplete");

                        var loader = managerType
                            .GetProperty("activeLoader", BindingFlags.Public | BindingFlags.Instance)
                            ?.GetValue(manager);
                        if (loader != null) activeLoaderName = loader.GetType().Name;
                    }
                }
            }
            catch (Exception)
            {
                // Leave the XR-management fields at their defaults.
            }

            int displayCount = 0;
            bool displayRunning = false;
            try
            {
                var displayType = FindType("UnityEngine.XR.XRDisplaySubsystem");
                var subsystemManager = FindType("UnityEngine.SubsystemManager");
                if (displayType != null && subsystemManager != null)
                {
                    var getSubsystems = subsystemManager
                        .GetMethods(BindingFlags.Public | BindingFlags.Static)
                        .FirstOrDefaultCompat(m => m.Name == "GetSubsystems" &&
                                                   m.IsGenericMethod &&
                                                   m.GetParameters().Length == 1);
                    if (getSubsystems != null)
                    {
                        var listType = typeof(List<>).MakeGenericType(displayType);
                        var list = Activator.CreateInstance(listType);
                        getSubsystems.MakeGenericMethod(displayType).Invoke(null, new[] { list });

                        displayCount = (int)listType.GetProperty("Count").GetValue(list);
                        var indexer = listType.GetProperty("Item");
                        for (int i = 0; i < displayCount; i++)
                        {
                            var display = indexer.GetValue(list, new object[] { i });
                            if (ReadBool(displayType, display, "running")) { displayRunning = true; break; }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            string loadedDeviceName = null;
            bool xrSettingsEnabled = false;
            try
            {
                var xrSettings = FindType("UnityEngine.XR.XRSettings");
                if (xrSettings != null)
                {
                    xrSettingsEnabled = ReadStaticBool(xrSettings, "enabled");
                    loadedDeviceName = xrSettings
                        .GetProperty("loadedDeviceName", BindingFlags.Public | BindingFlags.Static)
                        ?.GetValue(null) as string;
                }
            }
            catch (Exception)
            {
            }

            return new XrRuntimeStatus(managementPresent, managerPresent, automaticLoading,
                initializationComplete, activeLoaderName, displayCount, displayRunning,
                loadedDeviceName, xrSettingsEnabled);
        }

        /// <summary>Best-effort request to stop XR auto-loading (used by PC development mode).</summary>
        public static void TrySetAutomaticLoading(bool value)
        {
            try
            {
                var manager = GetManager();
                if (manager == null) return;
                manager.GetType()
                    .GetProperty("automaticLoading", BindingFlags.Public | BindingFlags.Instance)
                    ?.SetValue(manager, value);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Best-effort shutdown of a running XR loader.</summary>
        public static void TryStopXr()
        {
            try
            {
                var manager = GetManager();
                if (manager == null) return;
                var type = manager.GetType();

                var activeLoader = type
                    .GetProperty("activeLoader", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(manager);
                if (activeLoader == null) return;

                type.GetMethod("StopSubsystems", BindingFlags.Public | BindingFlags.Instance)
                    ?.Invoke(manager, null);
                type.GetMethod("DeinitializeLoader", BindingFlags.Public | BindingFlags.Instance)
                    ?.Invoke(manager, null);
            }
            catch (Exception)
            {
            }
        }

        static object GetManager()
        {
            var generalType = FindType("UnityEngine.XR.Management.XRGeneralSettings");
            if (generalType == null) return null;
            var instance = generalType
                .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                ?.GetValue(null);
            return instance == null
                ? null
                : generalType.GetProperty("Manager", BindingFlags.Public | BindingFlags.Instance)
                             ?.GetValue(instance);
        }

        static bool ReadBool(Type type, object target, string member)
        {
            var property = type.GetProperty(member, BindingFlags.Public | BindingFlags.Instance);
            if (property != null && property.PropertyType == typeof(bool))
                return (bool)property.GetValue(target);
            var field = type.GetField(member, BindingFlags.Public | BindingFlags.Instance);
            if (field != null && field.FieldType == typeof(bool))
                return (bool)field.GetValue(target);
            return false;
        }

        static bool ReadStaticBool(Type type, string member)
        {
            var property = type.GetProperty(member, BindingFlags.Public | BindingFlags.Static);
            return property != null && property.PropertyType == typeof(bool) &&
                   (bool)property.GetValue(null);
        }

        static Type FindType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = null;
                try { type = assembly.GetType(fullName, false); } catch (Exception) { }
                if (type != null) return type;
            }
            return null;
        }
    }

    static class ReflectionCompat
    {
        /// <summary>Local FirstOrDefault so this file needs no System.Linq import.</summary>
        public static MethodInfo FirstOrDefaultCompat(this MethodInfo[] source, Func<MethodInfo, bool> predicate)
        {
            foreach (var item in source) if (predicate(item)) return item;
            return null;
        }
    }
}
