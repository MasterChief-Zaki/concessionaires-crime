using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// One scene being read on the loader threads, together with the heavy resources its own code loads as it starts, and
/// held until it is on screen, so its _Ready finds them already loaded. <see cref="Poll"/> it every frame until it is
/// <see cref="Done"/>: Godot cannot call a threaded load off, and one that is never collected is never let go.
/// </summary>
public sealed class SceneLoad
{
    private readonly List<string> _pending = [];
    private readonly Dictionary<string, float> _read = [];
    private readonly HashSet<string> _failed = [];
    private readonly List<Resource> _held = [];
    private readonly Godot.Collections.Array _progress = [];
    private readonly int _count;

    public SceneLoad(string path, IEnumerable<string> companions)
    {
        Path = path;
        string[] paths = [path, .. companions.Distinct()];
        _count = paths.Length;
        foreach (var p in paths)
        {
            if (ResourceLoader.LoadThreadedRequest(p) == Error.Ok)
            {
                _pending.Add(p);
            }
            else
            {
                _failed.Add(p);
            }
        }
    }

    public string Path { get; }

    public bool Done => _pending.Count == 0;

    /// <summary>How much of it has been read, 0 to 1.</summary>
    public float Fraction => _read.Values.Sum() / _count;

    /// <summary>The scene, once it has been read; null while it loads or when it could not be.</summary>
    public PackedScene? Scene => _held.FirstOrDefault(r => r.ResourcePath == Path) as PackedScene;

    /// <summary>What could not be read. The scene's own code tries those again and reports them.</summary>
    public IEnumerable<string> FailedCompanions => _failed.Where(p => p != Path);

    /// <summary>Collects what has been read since the last call.</summary>
    public void Poll()
    {
        foreach (var p in _pending.ToArray())
        {
            var status = ResourceLoader.LoadThreadedGetStatus(p, _progress);
            _read[p] = _progress.Count > 0 ? (float)_progress[0].AsDouble() : 0f;
            if (status == ResourceLoader.ThreadLoadStatus.InProgress)
            {
                continue;
            }

            _pending.Remove(p);
            if (status == ResourceLoader.ThreadLoadStatus.Loaded && ResourceLoader.LoadThreadedGet(p) is { } resource)
            {
                _held.Add(resource);
                _read[p] = 1f;
            }
            else
            {
                _failed.Add(p);
            }
        }
    }

    /// <summary>Lets go of what was read: the scene is on screen and holds its own, or nobody wants it any more.</summary>
    public void Release() => _held.Clear();
}
