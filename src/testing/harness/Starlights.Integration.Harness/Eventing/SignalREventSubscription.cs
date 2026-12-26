namespace Starlights.Integration.Eventing;

/// <summary>
/// Maps one SignalR method to its typed notification payload.
/// </summary>
public sealed class SignalREventSubscription
{
    private SignalREventSubscription(string eventName, Type payloadType)
    {
        EventName = eventName;
        PayloadType = payloadType;
    }

    /// <summary>
    /// Gets the SignalR method name.
    /// </summary>
    public string EventName { get; }

    /// <summary>
    /// Gets the payload type deserialized for this method.
    /// </summary>
    public Type PayloadType { get; }

    /// <summary>
    /// Creates an explicit mapping for a notification contract.
    /// </summary>
    public static SignalREventSubscription For<T>(string eventName) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        return new(eventName, typeof(T));
    }
}
