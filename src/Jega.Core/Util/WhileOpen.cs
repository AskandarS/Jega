namespace Jega.Core;

/// <summary>What is kept for a document while it is open (a no to a question, a warning given, a problem to say). One
/// no longer open is held until Prune or the next look, whichever comes first.</summary>
public sealed class WhileOpen<TKey, TValue>(Func<TKey, bool> open, Func<TKey, TKey, bool> same) where TKey : class
{
    // Matched by $same, never by a hash: Revit can't be trusted to hash a closed document, and needn't hand out the
    // same object for the same one. Few are open at a time, so a list.
    private readonly List<(TKey Key, TValue Value)> _kept = [];

    /// <summary>Kept for $key, replacing what was.</summary>
    public void Set(TKey key, TValue value)
    {
        var at = IndexOf(key);
        if (at >= 0)
        {
            _kept[at] = (_kept[at].Key, value);
        }
        else
        {
            _kept.Add((key, value));
        }
    }

    /// <summary>Kept for $key unless something is already: true if it was added.</summary>
    public bool Add(TKey key, TValue value)
    {
        if (IndexOf(key) >= 0)
        {
            return false;
        }
        _kept.Add((key, value));
        return true;
    }

    /// <summary>Whether anything is kept for $key.</summary>
    public bool Has(TKey key) => IndexOf(key) >= 0;

    /// <summary>What is kept for $key, still kept; false when none.</summary>
    public bool TryGet(TKey key, out TValue? value)
    {
        var at = IndexOf(key);
        value = at >= 0 ? _kept[at].Value : default;
        return at >= 0;
    }

    /// <summary>Nothing kept, open or not.</summary>
    public void Clear() => _kept.Clear();

    /// <summary>What is kept for $key, no longer kept; default when none.</summary>
    public TValue? Take(TKey key)
    {
        var at = IndexOf(key);
        if (at < 0)
        {
            return default;
        }
        var value = _kept[at].Value;
        _kept.RemoveAt(at);
        return value;
    }

    /// <summary>How many are kept, the closed ones dropped first.</summary>
    public int Count
    {
        get
        {
            Prune();
            return _kept.Count;
        }
    }

    /// <summary>Drops every one no longer open; never compares them.</summary>
    public void Prune() => _kept.RemoveAll(k => !open(k.Key));

    private int IndexOf(TKey key)
    {
        Prune();
        return _kept.FindIndex(k => same(k.Key, key));
    }
}
