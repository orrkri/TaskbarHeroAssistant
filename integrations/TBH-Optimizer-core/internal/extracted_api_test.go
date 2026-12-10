package internal

import (
	"encoding/json"
	"math"
	"testing"
)

func TestExtractedRatesIncludesZeroYieldIntervals(t *testing.T) {
	rounds := []ExtractedRound{
		{StageKey: 1, DurationSeconds: 60, GoldGained: 10, TeamXPGained: 30, HeroCount: 3, HeroLevel: 20, Drops: map[int]int{100: 2}},
		{StageKey: 1, DurationSeconds: 60, HeroCount: 3, HeroLevel: 20},
	}
	got, err := ExtractedRates(ExtractedRatesRequest{Rounds: rounds})
	if err != nil {
		t.Fatal(err)
	}
	s := got.Report.Stages[1]
	if s.TotalRuns != 2 || s.AvgTimeSpent != 60 || s.AvgGoldPerHour != 300 || s.AvgXpPerHour != 300 || s.AvgItemsPerHour != 60 || got.TotalDurationSeconds != 120 {
		t.Fatalf("cumulative rates must include failures: %+v %+v", got, s)
	}
	if got.Metadata.BundledDataUsed || got.Metadata.SourceCommit != "c5732bf" {
		t.Fatalf("wrong provenance: %+v", got.Metadata)
	}
	rounds[1].HeroCount = 2
	if _, err := ExtractedRates(ExtractedRatesRequest{Rounds: rounds}); err == nil {
		t.Fatal("mixed team-size denominator must be rejected")
	}
}

func TestExtractedRatesValidation(t *testing.T) {
	valid := ExtractedRound{StageKey: 1, DurationSeconds: 1, HeroCount: 1, HeroLevel: 1}
	for _, mutate := range []func(*ExtractedRound){
		func(r *ExtractedRound) { r.DurationSeconds = 0 }, func(r *ExtractedRound) { r.GoldGained = -1 },
		func(r *ExtractedRound) { r.TeamXPGained = math.Inf(1) }, func(r *ExtractedRound) { r.HeroCount = 0 },
		func(r *ExtractedRound) { r.Drops = map[int]int{10: -1} }, func(r *ExtractedRound) { r.StageKey = 0 },
	} {
		r := valid
		mutate(&r)
		if _, err := ExtractedRates(ExtractedRatesRequest{Rounds: []ExtractedRound{r}}); err == nil {
			t.Fatalf("accepted invalid round: %+v", r)
		}
	}
}

func TestExtractedProjectUsesProvidedSamples(t *testing.T) {
	got, err := ExtractedProject(ExtractedProjectRequest{Samples: []ExtractedTimeSample{
		{HP: 1000, Waves: 2, TimeSeconds: 20}, {HP: 3000, Waves: 3, TimeSeconds: 45},
	}, Target: ExtractedProjectionTarget{HP: 2000, Waves: 4}})
	if err != nil {
		t.Fatal(err)
	}
	if math.Abs(got.EffectiveDPS-100) > 1e-6 || math.Abs(got.OverheadPerWaveSeconds-5) > 1e-6 || math.Abs(got.EstimatedSeconds-40) > 1e-6 {
		t.Fatalf("wrong fit: %+v", got)
	}
	if _, err := ExtractedProject(ExtractedProjectRequest{Samples: []ExtractedTimeSample{{HP: 100, Waves: 2, TimeSeconds: 3}}, Target: ExtractedProjectionTarget{HP: 100, Waves: 2}}); err == nil {
		t.Fatal("accepted insufficient samples")
	}
}

func TestExtractedInspectKeepsOriginalSlots(t *testing.T) {
	raw := json.RawMessage(`{"commonSaveData":{"arrangedHeroKey":[101]},"heroSaveDatas":[{"heroKey":101,"HeroLevel":20,"HeroExp":"12.5","IsUnLock":true,"equippedItemIds":[11,0]}],"itemSaveDatas":[{"ItemKey":301,"UniqueId":11}],"inventorySaveDatas":[{"Index":7,"ItemUniqueId":11,"IsUnlock":false,"future":9},{"Index":99,"ItemUniqueId":999,"IsUnlock":true}],"stashSaveDatas":[],"tradingStashSaveDatas":[]}`)
	got, err := ExtractedInspect(raw)
	if err != nil {
		t.Fatal(err)
	}
	if len(got.Inventory) != 1 || got.Inventory[0].SlotIndex != 7 || len(got.ActiveHeroes) != 1 || len(got.HeroEquipment) != 1 {
		t.Fatalf("upstream resolvers not preserved: %+v", got)
	}
	var slots []map[string]any
	if err := json.Unmarshal(got.RawSlots.Inventory, &slots); err != nil {
		t.Fatal(err)
	}
	if len(slots) != 2 || slots[0]["future"] != float64(9) || got.IsCapacityModel {
		t.Fatalf("raw slot arrays or semantics changed: %+v", got)
	}
	if _, err := ExtractedInspect(json.RawMessage(`null`)); err == nil {
		t.Fatal("accepted null save")
	}
}

func TestExtractedDiffRequiresExplicitCrossLevelCurve(t *testing.T) {
	before, after := InnerSaveData{}, InnerSaveData{}
	before.HeroSaveDatas = []Hero{{HeroKey: 101, HeroLevel: 10, HeroExp: 900}}
	after.HeroSaveDatas = []Hero{{HeroKey: 101, HeroLevel: 11, HeroExp: 50}}
	got, err := ExtractedDiff(ExtractedDiffRequest{Before: before, After: after})
	if err != nil {
		t.Fatal(err)
	}
	if got.Heroes[0].Known || got.TeamXPGained != nil {
		t.Fatalf("must not invoke legacy level fallback: %+v", got)
	}
	got, err = ExtractedDiff(ExtractedDiffRequest{Before: before, After: after, LevelCurve: map[int]float64{10: 1000}})
	if err != nil || !got.Heroes[0].Known || *got.Heroes[0].XPGained != 150 {
		t.Fatalf("explicit curve result: %+v %v", got, err)
	}
	after.HeroSaveDatas[0].HeroLevel = 10
	after.HeroSaveDatas[0].HeroExp = 950
	got, err = ExtractedDiff(ExtractedDiffRequest{Before: before, After: after})
	if err != nil || *got.TeamXPGained != 50 {
		t.Fatalf("same-level delta: %+v %v", got, err)
	}
}

func TestExtractedDiffIncompleteRosterIsUnknown(t *testing.T) {
	before, after := InnerSaveData{}, InnerSaveData{}
	before.HeroSaveDatas = []Hero{{HeroKey: 101, HeroLevel: 10, HeroExp: 20}, {HeroKey: 201, HeroLevel: 10, HeroExp: 30}}
	after.HeroSaveDatas = []Hero{{HeroKey: 101, HeroLevel: 10, HeroExp: 40}}
	got, err := ExtractedDiff(ExtractedDiffRequest{Before: before, After: after})
	if err != nil {
		t.Fatal(err)
	}
	if got.TeamXPGained != nil || len(got.Heroes) != 2 || got.Heroes[1].Known {
		t.Fatalf("incomplete roster must not become a known team delta: %+v", got)
	}
}
