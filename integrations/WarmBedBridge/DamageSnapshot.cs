using System;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using TbhDpsMeter;
using UnityEngine;

namespace TbhHelper
{
    [BepInPlugin("tbh.helper.damagesnapshot", "TBH Helper Damage Snapshot", "1.1.0")]
    [BepInDependency("tbh.dpsmeter", "0.9.24")]
    public sealed class DamageSnapshotPlugin : BasePlugin
    {
        public override void Load()
        {
            try { MonsterDamage142.Install(Log); }
            catch (Exception ex) { Log.LogWarning("DPS adapter unavailable: " + ex.GetType().Name); }
            AddComponent<DamageSnapshotBehaviour>();
        }
    }

    public sealed class DamageSnapshotBehaviour : MonoBehaviour
    {
        private static readonly string Destination = Path.Combine(Paths.ConfigPath, "tbh-helper-live.tsv");
        private static readonly string Temporary = Destination + "." + Environment.ProcessId + ".tmp";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private float nextWrite;

        public DamageSnapshotBehaviour(IntPtr pointer) : base(pointer) { }

        public void Update()
        {
            float elapsed = Time.unscaledTime;
            if (elapsed < nextWrite) return;
            nextWrite = elapsed + 1f;
            DpsTracker tracker = TbhDpsMeter.Plugin.Tracker;
            if (tracker == null) return;

            float now = Time.time;
            float lastHit = tracker.LastDamageTime;
            // Use the meter's own three-second idle hold. GetSnapshot trims its shared live window.
            var snapshot = tracker.GetSnapshot(Math.Min(now, lastHit + 3f));
            float idleSeconds = snapshot.Hits == 0 ? -1f : Math.Max(0f, now - lastHit);
            string payload = Format(snapshot, idleSeconds);
            try {
                File.WriteAllText(Temporary, payload, Utf8);
                File.Move(Temporary, Destination, true);
            } catch (IOException) {
                // A reader may temporarily deny replacement. Retry with the next snapshot.
            } catch (UnauthorizedAccessException) { }
        }

        internal static string Format(DpsTracker.Snapshot snapshot, float idleSeconds)
        {
            var text = new StringBuilder();
            text.AppendFormat(CultureInfo.InvariantCulture, "TBH-DPS-1\t{0}\t{1}\t{2:R}\t{3}\t{4:R}\n",
                Environment.ProcessId, snapshot.Active ? 1 : 0, snapshot.DurationSeconds, snapshot.Hits, idleSeconds);
            double unknown = 0;
            foreach (var hero in snapshot.ByChar) {
                if (!(hero.Amount > 0) || double.IsInfinity(hero.Amount)) continue;
                if (hero.CharKey <= 0) unknown += hero.Amount;
                else text.AppendFormat(CultureInfo.InvariantCulture, "{0}\t{1:R}\n", hero.CharKey, hero.Amount);
            }
            if (unknown > 0) text.AppendFormat(CultureInfo.InvariantCulture, "0\t{0:R}\n", unknown);
            return text.ToString();
        }
    }
}
