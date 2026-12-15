namespace HomeAssistant.Addon.PortainerMonitor.Tests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HomeAssistant.Addon.PortainerMonitor.Mqtt;
using MQTTnet;
using MQTTnet.Internal;
using MQTTnet.Protocol;

/// <summary>
/// Records MQTT publication attempts and simulates incoming messages and availability changes without a broker.
/// </summary>
internal sealed class RecordingMqttClient : IMqttClient
{
    #region Static Fields

    #endregion

    #region Private Fields

    private readonly Dictionary<string, List<Func<MqttMessageEventArgs, Task>>> _subscriptions = new(StringComparer.Ordinal);
    private readonly AsyncEvent<ConnectionStateChangedEventArgs> _connectionStateChanged = new();
    private readonly AsyncEvent<AvailabilityChangedEventArgs> _homeAssistantAvailabilityChanged = new();

    #endregion

    #region Constructors

    #endregion

    #region Events

    /// <inheritdoc />
    public event Func<ConnectionStateChangedEventArgs, Task> ConnectionStateChangedAsync
    {
        add => _connectionStateChanged.AddHandler(value);
        remove => _connectionStateChanged.RemoveHandler(value);
    }

    /// <inheritdoc />
    public event Func<AvailabilityChangedEventArgs, Task> HomeAssistantAvailabilityChangedAsync
    {
        add => _homeAssistantAvailabilityChanged.AddHandler(value);
        remove => _homeAssistantAvailabilityChanged.RemoveHandler(value);
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public bool IsConnected { get; private set; } = true;

    /// <inheritdoc />
    public bool IsHomeAssistantAvailable { get; private set; } = true;

    /// <summary>
    /// Gets the recorded MQTT publication attempts, including failed attempts.
    /// </summary>
    internal List<(string Topic, string? Payload, MqttQualityOfServiceLevel Level, bool Retain)> Publications { get; } = [];

    /// <summary>
    /// Gets the unsubscribed topics.
    /// </summary>
    internal List<string> Unsubscriptions { get; } = [];

    /// <summary>
    /// Gets or sets the topic whose next publication should fail once, then return to normal behavior.
    /// </summary>
    internal string? FailNextPublicationOnTopic { get; set; }

    #endregion

    #region Public Methods

    /// <inheritdoc />
    public Task SubscribeAsync(string topic, Func<MqttMessageEventArgs, Task> callback)
    {
        if (!_subscriptions.TryGetValue(topic, out var callbacks))
        {
            callbacks = [];
            _subscriptions.Add(topic, callbacks);
        }

        callbacks.Add(callback);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task UnsubscribeAsync(string topic, Func<MqttMessageEventArgs, Task> callback)
    {
        Unsubscriptions.Add(topic);
        if (_subscriptions.TryGetValue(topic, out var callbacks))
        {
            callbacks.Remove(callback);
            if (callbacks.Count == 0)
            {
                _subscriptions.Remove(topic);
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool> PublishAsync(string topic, string? payload, MqttQualityOfServiceLevel level = MqttQualityOfServiceLevel.AtMostOnce, bool retain = false)
    {
        Publications.Add((topic, payload, level, retain));
        if (!string.Equals(topic, FailNextPublicationOnTopic, StringComparison.Ordinal))
            return Task.FromResult(true);

        FailNextPublicationOnTopic = null;
        return Task.FromResult(false);
    }

    /// <summary>
    /// Simulates an MQTT connection notification, including a reconnect without a preceding disconnect notification.
    /// </summary>
    /// <param name="isConnected">The connection state to report to subscribers.</param>
    /// <returns>A task that completes after all connection event handlers have completed.</returns>
    internal Task SetConnectionStateAsync(bool isConnected)
    {
        IsConnected = isConnected;
        return _connectionStateChanged.InvokeAsync(new ConnectionStateChangedEventArgs(this, isConnected));
    }

    /// <summary>
    /// Simulates a Home Assistant availability notification, including repeated online notifications.
    /// </summary>
    /// <param name="isAvailable">The availability state to report to subscribers.</param>
    /// <returns>A task that completes after all availability event handlers have completed.</returns>
    internal Task SetHomeAssistantAvailabilityAsync(bool isAvailable)
    {
        IsHomeAssistantAvailable = isAvailable;
        return _homeAssistantAvailabilityChanged.InvokeAsync(new AvailabilityChangedEventArgs(this, isAvailable));
    }

    /// <summary>
    /// Delivers an incoming message to the callbacks currently registered for the topic.
    /// </summary>
    /// <param name="topic">The incoming MQTT topic.</param>
    /// <param name="payload">The decoded message payload, or <c>null</c> for a missing payload.</param>
    /// <param name="retain">Whether the message was retained by the broker.</param>
    /// <returns>A task that completes after all subscribed callbacks have completed.</returns>
    internal Task ReceiveAsync(string topic, string? payload, bool retain = false)
    {
        return CaptureDelivery(topic, payload, retain)();
    }

    /// <summary>
    /// Captures the current callbacks to simulate a message already dispatched before a subscription is removed.
    /// </summary>
    /// <param name="topic">The incoming MQTT topic.</param>
    /// <param name="payload">The decoded message payload, or <c>null</c> for a missing payload.</param>
    /// <param name="retain">Whether the message was retained by the broker.</param>
    /// <returns>A deferred delivery that invokes the captured callbacks, even after unsubscription.</returns>
    internal Func<Task> CaptureDelivery(string topic, string? payload, bool retain = false)
    {
        var callbacks = _subscriptions.TryGetValue(topic, out var subscribedCallbacks) ? subscribedCallbacks.ToArray() : Array.Empty<Func<MqttMessageEventArgs, Task>>();
        var builder = new MqttApplicationMessageBuilder().WithTopic(topic);
        if (payload != null)
        {
            builder.WithPayload(payload);
        }

        if (retain)
        {
            builder.WithRetainFlag();
        }

        var args = new MqttMessageEventArgs(builder.Build(), payload);
        return async () =>
        {
            foreach (var callback in callbacks)
            {
                await callback(args).ConfigureAwait(false);
            }
        };
    }

    #endregion

    #region Private Methods

    #endregion
}
