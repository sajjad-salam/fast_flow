using System.Diagnostics;
using static FastFlow.Native.NativeMethods;

namespace FastFlow.UI;

/// <summary>
/// A value that follows its target like a mass on a spring. Changing the target mid-flight keeps the velocity,
/// so interrupted animations bend towards the new target instead of restarting.
/// </summary>
internal struct Spring
{
    private readonly float _stiffness;
    private readonly float _damping;
    private readonly float _epsilon;
    private float _velocity;

    /// <param name="response">Roughly how long a move takes, in seconds.</param>
    /// <param name="bounce">0 settles without overshoot; towards 1 it wobbles more.</param>
    /// <param name="epsilon">Distance from the target at which the spring counts as settled.</param>
    public Spring(float response, float bounce = 0.25f, float epsilon = 0.002f)
    {
        var omega = 2 * MathF.PI / response;
        _stiffness = omega * omega;
        _damping = 2 * (1 - bounce) * omega;
        _epsilon = epsilon;
    }

    public float Value { get; private set; }
    public float Target { get; set; }

    /// <summary>Jumps to a value without animating.</summary>
    public void Snap(float value)
    {
        Value = Target = value;
        _velocity = 0;
    }

    public void Kick(float velocity) => _velocity += velocity;

    /// <summary>Continues from another spring's position and speed, with this one's stiffness.</summary>
    public Spring From(Spring other)
    {
        var copy = this;
        copy.Value = other.Value;
        copy.Target = other.Target;
        copy._velocity = other._velocity;
        return copy;
    }

    /// <summary>Advances the spring; false once it has settled.</summary>
    public bool Step(float dt)
    {
        if (!Animator.Enabled)
        {
            Snap(Target);
            return false;
        }
        for (var left = dt; left > 0; left -= 0.004f)
        {
            var h = Math.Min(left, 0.004f);
            _velocity += (_stiffness * (Target - Value) - _damping * _velocity) * h;
            Value += _velocity * h;
        }
        if (Math.Abs(Target - Value) > _epsilon || Math.Abs(_velocity) > _epsilon * 20)
            return true;
        Snap(Target);
        return false;
    }
}

/// <summary>One UI timer that drives every running animation, and stops when nothing moves.</summary>
internal static class Animator
{
    private static readonly System.Windows.Forms.Timer Timer = CreateTimer();
    private static readonly List<Func<float, bool>> Running = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static double _last;

    /// <summary>False when "Animation effects" is off in the Windows accessibility settings: everything then jumps into place.</summary>
    public static bool Enabled { get; private set; } = ReadEnabled();

    /// <summary>Calls <paramref name="step"/> with the elapsed seconds on every frame until it returns false.</summary>
    public static void Start(Func<float, bool> step)
    {
        if (Running.Contains(step))
            return;
        if (Running.Count == 0)
        {
            Enabled = ReadEnabled();
            _last = Clock.Elapsed.TotalSeconds;
            Timer.Start();
        }
        Running.Add(step);
    }

    private static System.Windows.Forms.Timer CreateTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 10 };
        timer.Tick += (_, _) =>
        {
            var now = Clock.Elapsed.TotalSeconds;
            // After a hiccup continue from where things were instead of jumping ahead.
            var dt = (float)Math.Min(now - _last, 0.04);
            _last = now;
            foreach (var step in Running.ToArray())
            {
                if (!step(dt))
                    Running.Remove(step);
            }
            if (Running.Count == 0)
                Timer.Stop();
        };
        return timer;
    }

    private static bool ReadEnabled() =>
        !SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out var enabled, 0) || enabled != 0;
}
