namespace Demo.Platform.Taxes;

/// <summary>
/// Changes a store's taxes from a date on. Rows are added to and removed from the list given; a row that has already
/// started is only ever ended, so past dates keep the rate they had.
/// </summary>
public static class TaxSchedule
{
    /// <summary>Sets a tax's rate, and what it taxes, from <paramref name="from"/>. Answers whether that changed anything.</summary>
    /// <param name="rates">The store's rows, with at least one for <paramref name="code"/>.</param>
    /// <param name="code">The tax.</param>
    /// <param name="rate">The rate as a fraction.</param>
    /// <param name="appliesTo">What it taxes.</param>
    /// <param name="from">The first date, today or later.</param>
    public static bool SetRate(ICollection<TaxComponent> rates, string code, decimal rate, IEnumerable<TaxCategoryKind> appliesTo, DateOnly from)
    {
        IReadOnlyList<TaxCategoryKind> kinds = [.. appliesTo.Distinct().Order()];
        var started = rates.Where(row => row.Code == code && row.EffectiveFrom <= from).MaxBy(row => row.EffectiveFrom);
        if (started is not null && started.Rate == rate && SameKinds(started.AppliesTo, kinds))
        {
            return false;
        }

        var like = started ?? rates.Where(row => row.Code == code).MinBy(row => row.EffectiveFrom)
            ?? throw new ArgumentException($"The store has no tax '{code}'.", nameof(code));
        var isSameRate = like.Rate == rate;
        if (like.EffectiveFrom == from)
        {
            like.Rate = rate;
            like.AppliesTo = kinds;
            like.SourceUrl = isSameRate ? like.SourceUrl : null;
            like.CheckedOn = isSameRate ? like.CheckedOn : null;
            return true;
        }

        rates.Add(new()
        {
            StoreId = like.StoreId,
            Code = code,
            Name = like.Name,
            Rate = rate,
            AppliesTo = kinds,
            EffectiveFrom = from,
            SortOrder = like.SortOrder,
            SourceUrl = isSameRate ? like.SourceUrl : null,
            CheckedOn = isSameRate ? like.CheckedOn : null,
        });
        return true;
    }

    /// <summary>
    /// Puts a store on a preset from <paramref name="today"/>: scheduled changes go, taxes the preset doesn't have end, and
    /// a store without any taxes also gets the preset's past rates. Answers whether that changed anything.
    /// </summary>
    public static bool Apply(ICollection<TaxComponent> rates, TaxPreset preset, Guid storeId, DateOnly today)
    {
        var wanted = preset.ComponentsFor(storeId);
        if (rates.Count == 0)
        {
            foreach (var row in wanted)
            {
                rates.Add(row);
            }

            return true;
        }

        var target = TaxComponent.InForce(wanted, today).ToDictionary(row => row.Code);
        var upcoming = wanted.Where(row => row.EffectiveFrom > today).ToList();
        var changed = false;
        foreach (var row in rates.Where(row => row.EffectiveFrom >= today && !IsWanted(row, target, upcoming, today)).ToList())
        {
            rates.Remove(row);
            changed = true;
        }

        var inForce = TaxComponent.InForce(rates, today).ToDictionary(row => row.Code);
        foreach (var row in inForce.Values.Where(row => !target.ContainsKey(row.Code)))
        {
            row.EffectiveUntil = today;
            changed = true;
        }

        foreach (var row in target.Values.Where(row => !(inForce.TryGetValue(row.Code, out var current) && IsSame(current, row))))
        {
            rates.Add(StartingOn(row, today));
            changed = true;
        }

        foreach (var row in upcoming.Where(row => !rates.Any(kept => kept.Code == row.Code && kept.EffectiveFrom == row.EffectiveFrom)))
        {
            rates.Add(row);
            changed = true;
        }

        return changed;
    }

    /// <summary>Whether a row that starts today or later is already what the preset asks for.</summary>
    private static bool IsWanted(TaxComponent row, Dictionary<string, TaxComponent> target, List<TaxComponent> upcoming, DateOnly today) =>
        row.EffectiveFrom == today
            ? target.TryGetValue(row.Code, out var current) && IsSame(row, current)
            : upcoming.Exists(next => next.Code == row.Code && next.EffectiveFrom == row.EffectiveFrom && IsSame(row, next));

    private static bool IsSame(TaxComponent row, TaxComponent wanted) =>
        row.Rate == wanted.Rate && row.Name == wanted.Name && SameKinds(row.AppliesTo, wanted.AppliesTo)
        && row.SourceUrl == wanted.SourceUrl && row.CheckedOn == wanted.CheckedOn;

    private static bool SameKinds(IEnumerable<TaxCategoryKind> one, IEnumerable<TaxCategoryKind> other) => one.ToHashSet().SetEquals(other);

    private static TaxComponent StartingOn(TaxComponent row, DateOnly date) => new()
    {
        StoreId = row.StoreId,
        Code = row.Code,
        Name = row.Name,
        Rate = row.Rate,
        AppliesTo = row.AppliesTo,
        EffectiveFrom = date,
        SortOrder = row.SortOrder,
        SourceUrl = row.SourceUrl,
        CheckedOn = row.CheckedOn,
    };
}
