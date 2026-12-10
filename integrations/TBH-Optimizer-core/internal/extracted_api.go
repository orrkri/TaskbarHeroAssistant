package internal

import (
	"bytes"
	"encoding/json"
	"fmt"
	"math"
	"sort"
)

// This adapter deliberately never loads save files, bundled game tables, or
// monitoring/updater state. Its results depend only on the supplied arguments.
type ExtractedMetadata struct {
	SourceRepository   string `json:"source_repository"`
	SourceCommit       string `json:"source_commit"`
	BundledDataVersion string `json:"bundled_data_version"`
	BundledDataUsed    bool   `json:"bundled_data_used"`
	Compatibility      string `json:"compatibility"`
}

func extractedMetadata() ExtractedMetadata {
	return ExtractedMetadata{SourceRepository: "https://github.com/Rupelio/TBH-Optimizer", SourceCommit: "c5732bf", BundledDataVersion: "1.00.21", BundledDataUsed: false,
		Compatibility: "Historical upstream model; not validated for game 1.3.2. No bundled game-data values are applied by these commands."}
}

type ExtractedModule struct {
	Name              string   `json:"name"`
	UpstreamFunctions []string `json:"upstream_functions"`
}

type ExtractedInfoResponse struct {
	Metadata  ExtractedMetadata `json:"metadata"`
	InputMode string            `json:"input_mode"`
	Modules   []ExtractedModule `json:"modules"`
}

func ExtractedInfo() ExtractedInfoResponse {
	return ExtractedInfoResponse{Metadata: extractedMetadata(), InputMode: "Explicit JSON only; offline; no automatic save discovery, decryption, monitoring, HTTP server, or updater.", Modules: []ExtractedModule{
		{Name: "rates", UpstreamFunctions: []string{"StageHistoryStore.Update(useEMA=false)", "StageHistoryStore.GenerateReport"}},
		{Name: "project", UpstreamFunctions: []string{"effectiveDPS", "estimateTimeDPS"}},
		{Name: "inspect", UpstreamFunctions: []string{"resolveInventory", "resolveHeroEquipment", "activeHeroes"}},
		{Name: "diff", UpstreamFunctions: []string{"CalibrateHeroStates", "computeRoundXp (same level only)"}},
	}}
}

type ExtractedRound struct {
	StageKey        int         `json:"stage_key"`
	DurationSeconds float64     `json:"duration_seconds"`
	GoldGained      float64     `json:"gold_gained"`
	TeamXPGained    float64     `json:"team_xp_gained"`
	HeroCount       int         `json:"hero_count"`
	HeroLevel       int         `json:"hero_level"`
	Drops           map[int]int `json:"drops"`
}
type ExtractedRatesRequest struct {
	Rounds []ExtractedRound `json:"rounds"`
}
type ExtractedRatesResponse struct {
	Metadata             ExtractedMetadata `json:"metadata"`
	Method               string            `json:"method"`
	XPScope              string            `json:"xp_scope"`
	TotalDurationSeconds float64           `json:"total_duration_seconds"`
	Report               AnalyticsReport   `json:"report"`
}

func finiteNonnegative(n float64) bool { return !math.IsNaN(n) && !math.IsInf(n, 0) && n >= 0 }
func finitePositive(n float64) bool    { return finiteNonnegative(n) && n > 0 }

func ExtractedRates(req ExtractedRatesRequest) (ExtractedRatesResponse, error) {
	result := ExtractedRatesResponse{Metadata: extractedMetadata(), Method: "cumulative totals; zero-yield intervals included; EMA disabled", XPScope: "team_xp_gained is team total; avg_xp_per_hour is per hero"}
	if len(req.Rounds) == 0 {
		return result, fmt.Errorf("rounds must not be empty")
	}
	var store StageHistoryStore
	counts := map[int]int{}
	catalogs := map[int]map[int]int{}
	maxInt := int(^uint(0) >> 1)
	for i, r := range req.Rounds {
		if r.StageKey <= 0 || r.HeroCount <= 0 || r.HeroLevel <= 0 || !finitePositive(r.DurationSeconds) || !finiteNonnegative(r.GoldGained) || !finiteNonnegative(r.TeamXPGained) {
			return result, fmt.Errorf("rounds[%d]: require positive stage_key, hero_count, hero_level and duration_seconds; rewards must be finite and nonnegative", i)
		}
		if old, ok := counts[r.StageKey]; ok && old != r.HeroCount {
			return result, fmt.Errorf("rounds[%d]: stage %d mixes hero_count; provide separate cohorts to preserve the per-hero XP denominator", i, r.StageKey)
		}
		counts[r.StageKey] = r.HeroCount
		if catalogs[r.StageKey] == nil {
			catalogs[r.StageKey] = map[int]int{}
		}
		dropCount := 0
		for key, n := range r.Drops {
			if key <= 0 || n < 0 || n > maxInt-dropCount || n > maxInt-catalogs[r.StageKey][key] {
				return result, fmt.Errorf("rounds[%d]: invalid drops key/count or count overflow", i)
			}
			dropCount += n
			catalogs[r.StageKey][key] += n
		}
		result.TotalDurationSeconds += r.DurationSeconds
		if !finitePositive(result.TotalDurationSeconds) {
			return result, fmt.Errorf("total duration overflow")
		}
		// Do not call isValidRound: it excludes zero-yield intervals upstream.
		store.Update(r.StageKey, r.DurationSeconds, r.GoldGained, r.TeamXPGained, false, 0, r.HeroCount, r.HeroLevel, dropCount, r.Drops)
		stats, _ := store.Get(r.StageKey)
		for _, v := range []float64{stats.AccumulatedTime, stats.AccumulatedGold, stats.AccumulatedXp, stats.AccumulatedItems, stats.AvgGoldPerHour, stats.AvgXpPerHour, stats.AvgItemsPerHour} {
			if !finiteNonnegative(v) {
				return result, fmt.Errorf("rounds[%d]: accumulated totals or rates overflow", i)
			}
		}
	}
	result.Report = store.GenerateReport()
	// GenerateReport iterates a map. Make equal positive-rate ties reproducible.
	for key, s := range result.Report.Stages {
		if s.AvgGoldPerHour > 0 && result.Report.BestGoldStage > key && s.AvgGoldPerHour == result.Report.Stages[result.Report.BestGoldStage].AvgGoldPerHour {
			result.Report.BestGoldStage = key
		}
		if s.AvgXpPerHour > 0 && result.Report.BestXpStage > key && s.AvgXpPerHour == result.Report.Stages[result.Report.BestXpStage].AvgXpPerHour {
			result.Report.BestXpStage = key
		}
	}
	return result, nil
}

type ExtractedTimeSample struct {
	HP          float64 `json:"hp"`
	Waves       float64 `json:"waves"`
	TimeSeconds float64 `json:"time_seconds"`
}
type ExtractedProjectionTarget struct {
	HP    float64 `json:"hp"`
	Waves float64 `json:"waves"`
}
type ExtractedProjectRequest struct {
	Samples []ExtractedTimeSample     `json:"samples"`
	Target  ExtractedProjectionTarget `json:"target"`
}
type ExtractedProjectResponse struct {
	Metadata               ExtractedMetadata `json:"metadata"`
	Model                  string            `json:"model"`
	EffectiveDPS           float64           `json:"effective_dps"`
	OverheadPerWaveSeconds float64           `json:"overhead_per_wave_seconds"`
	EstimatedSeconds       float64           `json:"estimated_seconds"`
}

func ExtractedProject(req ExtractedProjectRequest) (ExtractedProjectResponse, error) {
	result := ExtractedProjectResponse{Metadata: extractedMetadata(), Model: "upstream least-squares: time = hp / dps + waves * overhead; nonnegative overhead; 1-second estimate floor"}
	if len(req.Samples) < 2 || !finitePositive(req.Target.HP) || !finitePositive(req.Target.Waves) {
		return result, fmt.Errorf("provide at least two samples and a positive finite target hp/waves")
	}
	points := make([]timePoint, len(req.Samples))
	for i, p := range req.Samples {
		if !finitePositive(p.HP) || !finitePositive(p.Waves) || !finitePositive(p.TimeSeconds) {
			return result, fmt.Errorf("samples[%d]: hp, waves, time_seconds must be positive finite numbers", i)
		}
		points[i] = timePoint{HP: p.HP, Waves: p.Waves, Time: p.TimeSeconds}
	}
	dps, overhead, ok := effectiveDPS(points)
	if !ok || !finitePositive(dps) || !finiteNonnegative(overhead) {
		return result, fmt.Errorf("samples cannot produce a finite positive DPS fit (singular, inconsistent, or overflowing data)")
	}
	result.EffectiveDPS = dps
	result.OverheadPerWaveSeconds = overhead
	result.EstimatedSeconds = estimateTimeDPS(dps, overhead, req.Target.HP, req.Target.Waves)
	if !finitePositive(result.EstimatedSeconds) {
		return result, fmt.Errorf("projection overflow")
	}
	return result, nil
}

type ExtractedRawSlots struct {
	Inventory json.RawMessage `json:"inventorySaveDatas"`
	Stash     json.RawMessage `json:"stashSaveDatas"`
	Trading   json.RawMessage `json:"tradingStashSaveDatas"`
}
type ExtractedInspectResponse struct {
	Metadata        ExtractedMetadata `json:"metadata"`
	IsCapacityModel bool              `json:"is_capacity_model"`
	SlotSemantics   string            `json:"slot_semantics"`
	Inventory       []StoredItem      `json:"resolved_inventory"`
	HeroEquipment   []HeroEquipment   `json:"hero_equipment"`
	ActiveHeroes    []ActiveHero      `json:"active_heroes"`
	RawSlots        ExtractedRawSlots `json:"raw_slots"`
}

func ExtractedInspect(raw json.RawMessage) (ExtractedInspectResponse, error) {
	result := ExtractedInspectResponse{Metadata: extractedMetadata(), SlotSemantics: "Raw supplied slot arrays are preserved, including empty, locked, and unresolved references. Resolved inventory follows the upstream resolver and omits empty/unresolved references. Neither array length nor resolved item count is an inventory/stash capacity model."}
	var fields map[string]json.RawMessage
	if err := json.Unmarshal(raw, &fields); err != nil {
		return result, fmt.Errorf("InnerSaveData JSON: %w", err)
	}
	if fields == nil || fields["commonSaveData"] == nil || bytes.Equal(bytes.TrimSpace(fields["commonSaveData"]), []byte("null")) {
		return result, fmt.Errorf("provide an explicit decrypted InnerSaveData object with commonSaveData")
	}
	var save InnerSaveData
	if err := json.Unmarshal(raw, &save); err != nil {
		return result, fmt.Errorf("InnerSaveData schema: %w", err)
	}
	if err := validateExtractedHeroes(save.HeroSaveDatas); err != nil {
		return result, err
	}
	if !finiteNonnegative(save.CommonSaveData.PlayTime) || !finiteNonnegative(save.CubeSaveLevelData.Exp) {
		return result, fmt.Errorf("save playTime and cube experience must be finite and nonnegative")
	}
	rawArray := func(name string) json.RawMessage {
		if data, ok := fields[name]; ok {
			return append(json.RawMessage(nil), data...)
		}
		return json.RawMessage("[]")
	}
	result.RawSlots = ExtractedRawSlots{Inventory: rawArray("inventorySaveDatas"), Stash: rawArray("stashSaveDatas"), Trading: rawArray("tradingStashSaveDatas")}
	result.Inventory = resolveInventory(&save)
	result.HeroEquipment = resolveHeroEquipment(&save)
	result.ActiveHeroes = activeHeroes(&save)
	return result, nil
}

type ExtractedDiffRequest struct {
	Before     InnerSaveData   `json:"before"`
	After      InnerSaveData   `json:"after"`
	LevelCurve map[int]float64 `json:"level_curve"`
}
type ExtractedHeroDelta struct {
	HeroKey   int      `json:"hero_key"`
	FromLevel int      `json:"from_level"`
	ToLevel   int      `json:"to_level"`
	Known     bool     `json:"known"`
	XPGained  *float64 `json:"xp_gained"`
	Reason    string   `json:"reason,omitempty"`
}
type ExtractedDiffResponse struct {
	Metadata        ExtractedMetadata    `json:"metadata"`
	DurationSeconds float64              `json:"duration_seconds"`
	TeamXPGained    *float64             `json:"team_xp_gained"`
	CurveSemantics  string               `json:"curve_semantics"`
	Heroes          []ExtractedHeroDelta `json:"heroes"`
}

func validateExtractedHeroes(heroes []Hero) error {
	seen := map[int]bool{}
	for _, h := range heroes {
		if h.HeroKey <= 0 || h.HeroLevel <= 0 || !finiteNonnegative(float64(h.HeroExp)) || seen[h.HeroKey] {
			return fmt.Errorf("heroes must have unique positive keys, positive levels and finite nonnegative experience")
		}
		seen[h.HeroKey] = true
	}
	return nil
}

func ExtractedDiff(req ExtractedDiffRequest) (ExtractedDiffResponse, error) {
	result := ExtractedDiffResponse{Metadata: extractedMetadata(), CurveSemantics: "level_curve[level] is explicit XP required from that level to the next. Every crossed level must be supplied; no bundled curve or 15*L^4 fallback is used.", Heroes: []ExtractedHeroDelta{}}
	if err := validateExtractedHeroes(req.Before.HeroSaveDatas); err != nil {
		return result, err
	}
	if err := validateExtractedHeroes(req.After.HeroSaveDatas); err != nil {
		return result, err
	}
	if len(req.Before.HeroSaveDatas) == 0 || len(req.After.HeroSaveDatas) == 0 {
		return result, fmt.Errorf("before and after must contain explicit heroSaveDatas")
	}
	for level, xp := range req.LevelCurve {
		if level <= 0 || !finitePositive(xp) {
			return result, fmt.Errorf("level_curve keys and XP requirements must be positive and finite")
		}
	}
	beforeTime, afterTime := req.Before.CommonSaveData.PlayTime, req.After.CommonSaveData.PlayTime
	if !finiteNonnegative(beforeTime) || !finiteNonnegative(afterTime) || afterTime < beforeTime {
		return result, fmt.Errorf("playTime must be finite, nonnegative, and nondecreasing")
	}
	result.DurationSeconds = afterTime - beforeTime
	history := CalibrateHeroStates(req.Before.HeroSaveDatas)
	total, allKnown := 0.0, true
	currentKeys := map[int]bool{}
	for _, h := range req.After.HeroSaveDatas {
		currentKeys[h.HeroKey] = true
		old, exists := history[h.HeroKey]
		d := ExtractedHeroDelta{HeroKey: h.HeroKey, FromLevel: old.Level, ToLevel: h.HeroLevel}
		delta := 0.0
		switch {
		case !exists:
			d.Reason = "missing baseline hero"
		case h.HeroLevel < old.Level:
			d.Reason = "level decreased; reset or incompatible snapshots"
		case h.HeroLevel == old.Level:
			if float64(h.HeroExp) < old.Xp {
				d.Reason = "experience decreased at the same level"
			} else {
				delta = computeRoundXp([]Hero{h}, history)
				d.Known = true
			}
		default:
			d.Known = true
			if h.HeroLevel-old.Level > len(req.LevelCurve) {
				d.Known = false
			}
			if d.Known {
				for level := old.Level; level < h.HeroLevel; level++ {
					xp, ok := req.LevelCurve[level]
					if !ok {
						d.Known = false
						break
					}
					delta += xp
				}
			}
			if d.Known {
				delta += float64(h.HeroExp) - old.Xp
				if !finiteNonnegative(delta) {
					return result, fmt.Errorf("hero %d: curve/snapshot XP is inconsistent or overflows", h.HeroKey)
				}
			} else {
				d.Reason = "missing explicit XP requirements for one or more crossed levels"
			}
		}
		if d.Known {
			d.XPGained = &delta
			total += delta
			if !finiteNonnegative(total) {
				return result, fmt.Errorf("team XP overflow")
			}
		} else {
			allKnown = false
		}
		result.Heroes = append(result.Heroes, d)
	}
	for key, old := range history {
		if !currentKeys[key] {
			result.Heroes = append(result.Heroes, ExtractedHeroDelta{HeroKey: key, FromLevel: old.Level, Reason: "missing current hero"})
			allKnown = false
		}
	}
	sort.Slice(result.Heroes, func(i, j int) bool { return result.Heroes[i].HeroKey < result.Heroes[j].HeroKey })
	if allKnown {
		result.TeamXPGained = &total
	}
	return result, nil
}
