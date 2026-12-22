namespace SilverCopper.CoreSim.Simulation;

/// <summary>
/// A queue of commands to be applied at the start of the next day tick.
/// </summary>
public sealed class CommandQueue
{
    private readonly Queue<Command> _queue = new();

    public int Count => _queue.Count;

    public void Enqueue(Command command) => _queue.Enqueue(command);

    public Command? Dequeue() => _queue.Count > 0 ? _queue.Dequeue() : null;

    public void Clear() => _queue.Clear();
}
