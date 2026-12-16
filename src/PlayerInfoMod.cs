using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Webserver.UrlHandlers;

namespace PlayerInfoSSE
{
    /// <summary>
    /// Example mod adding one SSE channel: playerinfo.
    ///
    /// SseHandler reflects every concrete AbsEvent subclass in the loaded mod
    /// assemblies, constructs it with (SseHandler) and calls
    /// AddEvent(eventInstance.Name, eventInstance). That AddEvent call creates
    /// the permission module "webevent." + Name. Nothing else registers the
    /// channel; clients request it with /sse/?events=playerinfo.
    /// </summary>
    public class PlayerInfoMod : IModApi
    {
        internal static readonly List<PlayerInfoEvent> Instances = new List<PlayerInfoEvent>();
        private static Mod modInstance;
        private static DateTime lastConfigWriteUtc;
        private static long nextConfigCheckTicks;

        public void InitMod(Mod _modInstance)
        {
            modInstance = _modInstance;
            Settings.Load(_modInstance);
            lastConfigWriteUtc = ConfigWriteTimeUtc();

            ModEvents.GameUpdate.RegisterHandler(OnGameUpdate);
            ModEvents.WorldShuttingDown.RegisterHandler(OnWorldShuttingDown);
            ModEvents.GameShutdown.RegisterHandler(OnGameShutdown);

            Log.Out($"[PlayerInfoSSE] loaded: enabled={Settings.Enabled}, " +
                    $"interval={Settings.IntervalSeconds}s, sendOnSpawn={Settings.SendOnSpawn}");
        }

        private static void OnGameUpdate(ref ModEvents.SGameUpdateData _data)
        {
            long now = DateTime.UtcNow.Ticks;
            if (now < nextConfigCheckTicks)
            {
                return;
            }
            nextConfigCheckTicks = now + TimeSpan.TicksPerSecond;
            DateTime writeUtc = ConfigWriteTimeUtc();
            if (writeUtc == lastConfigWriteUtc)
            {
                return;
            }
            lastConfigWriteUtc = writeUtc;
            Settings.Load(modInstance);
            for (int i = 0; i < Instances.Count; i++)
            {
                Instances[i].ApplySettings();
            }
            Log.Out($"[PlayerInfoSSE] config reloaded: enabled={Settings.Enabled}, " +
                    $"interval={Settings.IntervalSeconds}s, sendOnSpawn={Settings.SendOnSpawn}");
        }

        private static DateTime ConfigWriteTimeUtc()
        {
            string file = Settings.FilePath;
            if (string.IsNullOrEmpty(file))
            {
                return DateTime.MinValue;
            }
            try
            {
                return SdFile.Exists(file) ? SdFile.GetLastWriteTimeUtc(file) : DateTime.MinValue;
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        internal static void Add(PlayerInfoEvent _event)
        {
            Instances.Add(_event);
            if (Settings.DebugLog)
            {
                Log.Out("[PlayerInfoSSE] channel ready: " + _event.Name +
                        " (permission module webevent." + _event.Name + ")");
            }
        }

        private static void OnWorldShuttingDown(ref ModEvents.SWorldShuttingDownData _data)
        {
            StopAll();
        }

        private static void OnGameShutdown(ref ModEvents.SGameShutdownData _data)
        {
            StopAll();
        }

        private static void StopAll()
        {
            for (int i = 0; i < Instances.Count; i++)
            {
                Instances[i].Stop();
            }
            Instances.Clear();
        }
    }

    internal static class Settings
    {
        internal static bool Enabled = true;
        internal static bool DebugLog;
        internal static int IntervalSeconds = 30;
        internal static bool SendOnSpawn = true;
        internal static string FilePath;

        internal static void Load(Mod _modInstance)
        {
            if (_modInstance == null)
            {
                return;
            }
            try
            {
                string file = _modInstance.Path + "/mod-config.xml";
                FilePath = file;
                if (!SdFile.Exists(file))
                {
                    Log.Warning("[PlayerInfoSSE] mod-config.xml not found - using defaults");
                    return;
                }
                XmlFile xml = new XmlFile(_modInstance.Path, "mod-config.xml");
                XElement root = xml.XmlDoc != null ? xml.XmlDoc.Root : null;
                if (root == null)
                {
                    Log.Warning("[PlayerInfoSSE] mod-config.xml has no root element - using defaults");
                    return;
                }

                Enabled = ReadBool(root, "Enabled", Enabled);
                DebugLog = ReadBool(root, "DebugLog", DebugLog);
                IntervalSeconds = ReadInt(root, "IntervalSeconds", IntervalSeconds);
                if (IntervalSeconds < 0)
                {
                    IntervalSeconds = 0;
                }
                else if (IntervalSeconds > 3600)
                {
                    IntervalSeconds = 3600;
                }
                SendOnSpawn = ReadBool(root, "SendOnSpawn", SendOnSpawn);
            }
            catch (Exception e)
            {
                Log.Warning("[PlayerInfoSSE] failed to read mod-config.xml - using defaults: " + e.Message);
            }
        }

        private static bool ReadBool(XElement _root, string _name, bool _fallback)
        {
            XElement element = _root.Element(_name);
            if (element == null)
            {
                return _fallback;
            }
            if (bool.TryParse(element.Value.Trim(), out bool value))
            {
                return value;
            }
            Log.Warning($"[PlayerInfoSSE] Config value '{_name}' = '{element.Value}' is not a bool - using {_fallback}");
            return _fallback;
        }

        private static int ReadInt(XElement _root, string _name, int _fallback)
        {
            XElement element = _root.Element(_name);
            if (element == null)
            {
                return _fallback;
            }
            if (int.TryParse(element.Value.Trim(), out int value))
            {
                return value;
            }
            Log.Warning($"[PlayerInfoSSE] Config value '{_name}' = '{element.Value}' is not an int - using {_fallback}");
            return _fallback;
        }
    }
}
