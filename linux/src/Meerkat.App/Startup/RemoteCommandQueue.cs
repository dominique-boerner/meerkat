using Meerkat.Platform.Remote;

namespace Meerkat.App.Startup;

/// <summary>
/// Keeps the commands that arrive while Meerkat is still starting. The sender is answered right away; the
/// commands are carried out, in their order, once there is something that can carry them out.
/// </summary>
public sealed class RemoteCommandQueue
{
    private readonly Lock _gate = new();
    private readonly Queue<RemoteCommand> _waiting = new();
    private Action<RemoteCommand>? _target;

    /// <summary>May be called on any thread.</summary>
    public void Receive(RemoteCommand command)
    {
        lock (_gate)
        {
            if (_target is null)
            {
                _waiting.Enqueue(command);
            }
            else
            {
                _target(command);
            }
        }
    }

    /// <param name="target">Must only hand the command on, as it is called while the queue is locked.</param>
    public void Attach(Action<RemoteCommand> target)
    {
        lock (_gate)
        {
            _target = target;
            while (_waiting.TryDequeue(out var command))
            {
                target(command);
            }
        }
    }
}
