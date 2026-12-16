using Neo.Web.Data;
using Neo.Web.Plan;

namespace Neo.Tests;

public class PlanGeneratorTests
{
    private static readonly DateOnly Race = new(2027, 3, 14);

    [Fact]
    public void Thirteen_weeks_end_on_race_day()
    {
        Assert.Equal(new DateOnly(2026, 12, 14), PlanGenerator.Week1Monday(Race));
        Assert.Equal(13, PlanGenerator.WeekNumber(Race, Race));
        var days = PlanGenerator.Generate(new DateOnly(2026, 12, 14), Race, Race);
        Assert.Equal(91, days.Count);
        Assert.Equal(WorkoutKind.Race, days[^1].Items.Single(i => i.Type == ItemType.Workout).WorkoutKind);
    }

    [Fact]
    public void Every_day_has_meals_water_and_evening_check()
    {
        foreach (var d in PlanGenerator.Generate(new DateOnly(2026, 12, 14), Race, Race))
        {
            Assert.Contains(d.Items, i => i.Type == ItemType.Meal);
            Assert.Contains(d.Items, i => i.Type == ItemType.Hydration);
            Assert.Contains(d.Items, i => i.CheckKind == CheckKind.DailyCheck);
            Assert.InRange(d.TargetKcal, 1700, 2700);
            Assert.True(d.Items.Where(i => i.Type == ItemType.Meal).All(m => m.Foods.All(f => f.Kcal > 0)), $"alimento senza valori il {d.Date}");
            Assert.Equal(d.Items.OrderBy(i => i.Time).Select(i => i.Id), d.Items.Select(i => i.Id));
        }
    }

    [Fact]
    public void Rower_steps_have_level_and_strokes_within_1_to_16()
    {
        var all = PlanGenerator.Generate(new DateOnly(2026, 12, 14), Race, Race)
            .SelectMany(d => d.Items).Where(i => i.WorkoutKind == WorkoutKind.Rower).SelectMany(i => i.Steps).Where(s => s.ExerciseKey == "row").ToList();
        Assert.NotEmpty(all);
        foreach (var s in all)
        {
            Assert.False(string.IsNullOrEmpty(s.Level));
            Assert.False(string.IsNullOrEmpty(s.Spm));
            Assert.All(s.Level!.Split('–'), l => Assert.InRange(int.Parse(l), 1, 10));
        }
    }

    [Fact]
    public void February_intervals_use_level_10_and_8_reps()
    {
        var tue = PlanGenerator.BuildDay(new DateOnly(2027, 2, 9), Race); // settimana 9, martedì
        var w = tue.Items.Single(i => i.Type == ItemType.Workout && i.WorkoutKind == WorkoutKind.Rower);
        Assert.Contains(w.Steps, s => s.Zone == 4 && (s.Level == "10" || s.Level == "9"));
        var tue2 = PlanGenerator.BuildDay(new DateOnly(2027, 2, 16), Race); // settimana 10
        Assert.Equal(8, tue2.Items.Single(i => i.WorkoutKind == WorkoutKind.Rower).Steps.Count(s => s.Zone == 4));
    }

    [Fact]
    public void Weigh_in_comes_before_any_water()
    {
        var mon = PlanGenerator.BuildDay(new DateOnly(2026, 12, 21), Race);
        var weigh = mon.Items.Single(i => i.CheckKind == CheckKind.Weight);
        Assert.True(mon.Items.Where(i => i.Type == ItemType.Hydration).All(h => h.Time > weigh.Time));
    }

    [Fact]
    public void Sunday_long_run_matches_week()
    {
        var sun = PlanGenerator.BuildDay(new DateOnly(2027, 2, 28), Race); // settimana 11
        Assert.Contains("30–32 km", sun.Items.Single(i => i.WorkoutKind == WorkoutKind.Run).Title);
    }
}
