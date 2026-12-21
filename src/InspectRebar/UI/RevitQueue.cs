using System;
using System.Collections.Concurrent;
using Autodesk.Revit.UI;

namespace InspectRebar.UI;

/// <summary>Runs work from the modeless window in Revit's API context (one ExternalEvent, a queue of actions).</summary>
public sealed class RevitQueue : IExternalEventHandler
{
    private readonly ConcurrentQueue<Action<UIApplication>> _work = new();
    private readonly ExternalEvent _event;
    public event Action<Exception>? Failed;

    public RevitQueue() => _event = ExternalEvent.Create(this);

    public void Post(Action<UIApplication> action)
    {
        _work.Enqueue(action);
        _event.Raise();
    }

    public void Execute(UIApplication app)
    {
        while (_work.TryDequeue(out var action))
        {
            try { action(app); }
            catch (Exception ex) { Failed?.Invoke(ex); }
        }
    }

    public string GetName() => "Inspect Rebar";
}
