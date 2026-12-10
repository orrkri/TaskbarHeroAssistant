using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

internal sealed class WaveDpsView
{
    internal static readonly WaveDpsView Empty = new WaveDpsView("等待有效地图和波次", 0, 0, 0);
    internal readonly string State;
    internal readonly int Waves;
    internal readonly double Seconds;
    internal readonly double? EstimatedDps, MeanSecondsPerWave;

    internal WaveDpsView(string state, int waves, double seconds, double hp)
    {
        State = state;
        Waves = waves;
        Seconds = seconds;
        if (waves > 0 && seconds > 0) {
            EstimatedDps = hp / seconds;
            MeanSecondsPerWave = seconds / waves;
        }
    }
}

internal sealed class WaveDpsTracker
{
    // Save events can be sparse. Beyond one regular ~3-minute save period plus jitter,
    // two observations cannot reliably be associated with one stretch of play.
    private const int MaxSampleGapSeconds = 240;
    private sealed class StageModel { internal int Waves; internal double WaveHp; }
    private readonly Dictionary<int,StageModel> stages = new Dictionary<int,StageModel>();
    private readonly string version;
    private string team;
    private int stage, countedWaves;
    private int? lastWave;
    private double? lastPlayTime;
    private DateTime lastModified;
    private double seconds, pendingSeconds;

    internal WaveDpsTracker()
    {
        using (var stream = typeof(WaveDpsTracker).Assembly.GetManifestResourceStream("WaveHealth.tsv")) {
            if (stream == null) return;
            using (var reader = new StreamReader(stream)) {
                string[] header = (reader.ReadLine() ?? "").Split('\t');
                if (header.Length != 2 || header[0] != "version") return;
                version = header[1];
                string line;
                while ((line = reader.ReadLine()) != null) {
                    string[] row = line.Split('\t');
                    int key, waves;
                    double hp;
                    if (row.Length == 3 && int.TryParse(row[0],out key) && int.TryParse(row[1],out waves) && waves > 0 &&
                        double.TryParse(row[2], NumberStyles.Float, CultureInfo.InvariantCulture, out hp) && hp > 0 && !double.IsInfinity(hp))
                        stages.Add(key,new StageModel { Waves = waves, WaveHp = hp });
                }
            }
        }
    }

    private void ClearSamples()
    {
        countedWaves = 0;
        seconds = pendingSeconds = 0;
        lastWave = null;
    }

    // team contains stable hero keys. wave zero marks a restart or completion in the upstream model.
    // Measure visible forward changes only. A return to zero or a backwards jump never earns damage.
    internal WaveDpsView Observe(string gameVersion, int stageKey, int[] heroKeys, int? wave, double? playSeconds, DateTime modifiedUtc)
    {
        string roster = string.Join(",", (heroKeys ?? new int[0]).Where(k=>k>0).Distinct().OrderBy(k=>k));
        StageModel model;
        if (version == null || version != gameVersion || !stages.TryGetValue(stageKey, out model) || roster.Length == 0) {
            ClearSamples();
            string unavailable = version == null ? "缺少波次生命表" : version != gameVersion ? "当前版本缺少波次生命表" :
                roster.Length == 0 ? "等待出战队伍" : "此地图缺少完整的普通波生命数据";
            return new WaveDpsView(unavailable, 0, 0, 0);
        }
        if (stage != stageKey || team != roster) {
            ClearSamples();
            stage = stageKey;
            team = roster;
        }
        if (playSeconds.HasValue && (double.IsNaN(playSeconds.Value) || double.IsInfinity(playSeconds.Value) || playSeconds < 0)) playSeconds = null;
        string state = "等待普通波推进";
        if (!wave.HasValue || wave <= 0 || wave > model.Waves) {
            lastWave = null;
            pendingSeconds = 0;
            state = wave == 0 ? "结算或重新开局，等待普通波推进" : "等待可识别的普通波次";
        } else {
            if (lastWave.HasValue) {
                double wall = (modifiedUtc - lastModified).TotalSeconds;
                double dt = playSeconds.HasValue && lastPlayTime.HasValue ? playSeconds.Value - lastPlayTime.Value : wall;
                if (wall < 0 || wall > MaxSampleGapSeconds || dt < 0 || dt > MaxSampleGapSeconds || playSeconds.HasValue != lastPlayTime.HasValue) {
                    ClearSamples();
                    state = "采样时钟中断，等待新的推进区间";
                } else if (wave < lastWave) {
                    pendingSeconds = 0;
                    state = "波次回退，已忽略该区间";
                } else if (wall > 0) {
                    pendingSeconds += dt;
                    int advance = wave.Value - lastWave.Value;
                    if (advance > 0) {
                        if (pendingSeconds > 0) {
                            countedWaves += advance;
                            seconds += pendingSeconds;
                        } else state = "波次变化但时钟未推进，已忽略该区间";
                        pendingSeconds = 0;
                    }
                }
            }
            lastWave = wave;
        }
        lastModified = modifiedUtc;
        lastPlayTime = playSeconds;
        if (countedWaves > 0 && state == "等待普通波推进") state = playSeconds.HasValue ? "按已观测波次及游戏时间估算" : "按已观测波次及存档间隔估算";
        return new WaveDpsView(state, countedWaves, seconds, countedWaves * model.WaveHp);
    }
}
