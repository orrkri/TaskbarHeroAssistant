using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

internal static class WarmBedLive
{
    private static string WaitingForHits(FileInfo snapshot, DateTime start)
    {
        const string waiting = "已连接，等待本场伤害与计时。";
        try {
            var loader = new FileInfo(Path.Combine(snapshot.DirectoryName, "..", "LogOutput.log"));
            if (!loader.Exists || loader.LastWriteTimeUtc < start) return waiting;
            // The old meter can keep publishing a fresh, active header with zero hits forever.
            using (var stream = new FileStream(loader.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new BinaryReader(stream)) {
                string log = Encoding.UTF8.GetString(reader.ReadBytes((int)Math.Min(stream.Length, 1024 * 1024)));
                if (log.Contains("DPS event unavailable:") || log.Contains("DPS adapter unavailable:"))
                    return "伤害采集失败，请检查游戏插件版本或打开战报。";
                if (log.Contains("DamageHooks: no Monster (DamageInfo,bool) method found") &&
                    !log.Contains("DPS adapter ready:"))
                    return "伤害插件与游戏不兼容，请更新 DPS 桥接插件并重启游戏。";
            }
        } catch (IOException) { }
          catch (UnauthorizedAccessException) { }
        return waiting;
    }

    private static double Number(string value)
    {
        double result;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ||
            double.IsNaN(result) || double.IsInfinity(result))
            throw new InvalidDataException("伤害快照中有无效数值。");
        return result;
    }

    internal static LiveHeroDamage.Reading Read(string file, int gamePid, DateTime start, DateTime now)
    {
        var info = new FileInfo(file);
        if (!info.Exists || info.LastWriteTimeUtc < start) return null;
        if (now - info.LastWriteTimeUtc > TimeSpan.FromSeconds(10))
            return new LiveHeroDamage.Reading("个人伤害快照已停止更新，等待游戏继续。");
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            if (stream.Length > 16384) throw new InvalidDataException("伤害快照过大。");
            using (var reader = new StreamReader(stream, Encoding.UTF8)) {
                string[] header = (reader.ReadLine() ?? "").Split('\t');
                if (header.Length != 6 || header[0] != "TBH-DPS-1")
                    throw new InvalidDataException("无法识别伤害快照。");
                if (header[1] != gamePid.ToString(CultureInfo.InvariantCulture)) return null;
                if (header[2] == "0") return new LiveHeroDamage.Reading("本场战斗已结束，等待下一场。");
                if (header[2] != "1") throw new InvalidDataException("无效的战斗状态。");
                long hits;
                double seconds = Number(header[3]), idle = Number(header[5]);
                if (!long.TryParse(header[4], NumberStyles.None, CultureInfo.InvariantCulture, out hits) ||
                    seconds < 0 || idle < -1) throw new InvalidDataException("无效的战斗计时。");
                if (hits == 0) return new LiveHeroDamage.Reading(WaitingForHits(info,start));
                if (seconds == 0 || idle < 0)
                    return new LiveHeroDamage.Reading("已连接，等待本场伤害与计时。");
                if (idle > 45) return new LiveHeroDamage.Reading("45 秒未收到新伤害，等待下一场。");
                var damage = new Dictionary<int,double>();
                bool unknown = false;
                string line;
                while ((line = reader.ReadLine()) != null) {
                    string[] parts = line.Split('\t');
                    int key;
                    if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out key))
                        throw new InvalidDataException("无法读取伤害来源。");
                    double amount = Number(parts[1]);
                    if (amount <= 0 || damage.ContainsKey(key)) throw new InvalidDataException("无效的英雄伤害。");
                    if (key == 0) { unknown = true; continue; }
                    damage.Add(key,amount);
                }
                if (damage.Count == 0) return new LiveHeroDamage.Reading("已收到战斗事件，等待可归属到英雄的伤害。");
                var report = new HeroDpsReport(seconds, damage, unknown ? "本场实战 · 仅已归属" : "本场实战 · 已归属伤害");
                return new LiveHeroDamage.Reading("当前战斗 · 本场累计伤害 ÷ 从开战到最近命中的秒数", report);
            }
        }
    }
}
