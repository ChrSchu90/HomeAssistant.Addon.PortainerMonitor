namespace HomeAssistant.Addon.PortainerMonitor.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HomeAssistant.Addon.PortainerMonitor.Mqtt.HaEntities;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Tests MQTT command processing and publication behavior of Home Assistant entities.
/// </summary>
[TestClass]
public sealed class HaEntityBehaviorTests
{
    #region Static Fields

    #endregion

    #region Private Fields

    #endregion

    #region Test Constructors

    #endregion

    #region Test Preparation

    #endregion

    #region Tests

    /// <summary>
    /// Verifies that switch commands accept both configured payloads regardless of case, and reject invalid or empty payloads without changing state.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task SwitchCommandValidation()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaSwitch("test_switch", "Test", new HaDevice("test", "device", "Test"), mqtt);
        var commands = new List<bool>();
        entity.SwitchCommandReceived += e =>
        {
            commands.Add(e.CommandValue);
            return Task.CompletedTask;
        };
        await entity.PublishAsync(true);
        mqtt.Publications.Clear();

        await mqtt.ReceiveAsync(entity.CommandTopic!, "ON");
        CollectionAssert.AreEqual(new[] { true }, commands.ToArray());
        Assert.IsTrue(entity.IsChecked);
        AssertStatePublication(mqtt, entity, entity.StateOn);
        mqtt.Publications.Clear();

        foreach (var payload in new[] { null, string.Empty, " ", "invalid", " ON " })
        {
            await mqtt.ReceiveAsync(entity.CommandTopic!, payload);
            Assert.IsTrue(entity.IsChecked, $"Invalid command '{payload}' changed the state.");
            Assert.IsFalse(entity.IsCommandProcessingActive);
            Assert.HasCount(1, commands);
            Assert.HasCount(0, mqtt.Publications);
        }

        await mqtt.ReceiveAsync(entity.CommandTopic!, "OfF");
        CollectionAssert.AreEqual(new[] { true, false }, commands.ToArray());
        Assert.IsFalse(entity.IsChecked);
        AssertStatePublication(mqtt, entity, entity.StateOff);

        entity.PayloadOn = "enable";
        entity.PayloadOff = "disable";
        mqtt.Publications.Clear();
        await mqtt.ReceiveAsync(entity.CommandTopic!, "ON");
        Assert.HasCount(2, commands);
        Assert.IsFalse(entity.IsChecked);
        Assert.HasCount(0, mqtt.Publications);

        await mqtt.ReceiveAsync(entity.CommandTopic!, "ENABLE");
        Assert.IsTrue(entity.IsChecked);
        AssertStatePublication(mqtt, entity, entity.StateOn);
        mqtt.Publications.Clear();
        await mqtt.ReceiveAsync(entity.CommandTopic!, "disable");
        Assert.IsFalse(entity.IsChecked);
        AssertStatePublication(mqtt, entity, entity.StateOff);
        CollectionAssert.AreEqual(new[] { true, false, true, false }, commands.ToArray());
        Assert.IsFalse(entity.IsCommandProcessingActive);
    }

    /// <summary>
    /// Verifies that button commands accept the configured press payload regardless of case and reject invalid or empty payloads.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task ButtonCommandValidation()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaButton("test_button", "Test", new HaDevice("test", "device", "Test"), mqtt);
        var commands = new List<string>();
        entity.ButtonCommandReceived += e =>
        {
            commands.Add(e.Command);
            return Task.CompletedTask;
        };
        await entity.PublishAsync(true);
        mqtt.Publications.Clear();

        foreach (var payload in new [] { null, string.Empty, " ", "ON", " PRESS " })
        {
            await mqtt.ReceiveAsync(entity.CommandTopic!, payload);
            Assert.HasCount(0, commands);
            Assert.HasCount(0, mqtt.Publications);
        }

        await mqtt.ReceiveAsync(entity.CommandTopic!, "PRESS");
        await mqtt.ReceiveAsync(entity.CommandTopic!, "press");
        CollectionAssert.AreEqual(new[] { "PRESS", "press" }, commands.ToArray());

        entity.PayloadPress = "activate";
        await mqtt.ReceiveAsync(entity.CommandTopic!, "PRESS");
        Assert.HasCount(2, commands);
        await mqtt.ReceiveAsync(entity.CommandTopic!, "ACTIVATE");
        CollectionAssert.AreEqual(new[] { "PRESS", "press", "ACTIVATE" }, commands.ToArray());
    }

    /// <summary>
    /// Verifies that retained switch commands do not change the switch state or execute command handlers, while live commands are still accepted.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task RetainedSwitchCommandIgnored()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaSwitch("test_switch", "Test", new HaDevice("test", "device", "Test"), mqtt);
        var commands = new List<bool>();
        entity.SwitchCommandReceived += e =>
        {
            commands.Add(e.CommandValue);
            return Task.CompletedTask;
        };
        await entity.PublishAsync(true);
        mqtt.Publications.Clear();

        await mqtt.ReceiveAsync(entity.CommandTopic!, entity.PayloadOn, retain: true);
        Assert.IsFalse(entity.IsChecked);
        Assert.HasCount(0, commands);
        Assert.HasCount(0, mqtt.Publications);

        await mqtt.ReceiveAsync(entity.CommandTopic!, entity.PayloadOn);
        Assert.IsTrue(entity.IsChecked);
        AssertStatePublication(mqtt, entity, entity.StateOn);
        CollectionAssert.AreEqual(new[] { true }, commands.ToArray());
        mqtt.Publications.Clear();

        await mqtt.ReceiveAsync(entity.CommandTopic!, entity.PayloadOff, retain: true);
        Assert.IsTrue(entity.IsChecked);
        Assert.HasCount(1, commands);
        Assert.HasCount(0, mqtt.Publications);
        Assert.IsFalse(entity.IsCommandProcessingActive);
    }

    /// <summary>
    /// Verifies that retained press commands do not execute button handlers and that subsequent live presses are still accepted.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task RetainedButtonCommandIgnored()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaButton("test_button", "Test", new HaDevice("test", "device", "Test"), mqtt);
        var commandCount = 0;
        entity.ButtonCommandReceived += _ =>
        {
            commandCount++;
            return Task.CompletedTask;
        };
        await entity.PublishAsync(true);
        mqtt.Publications.Clear();

        await mqtt.ReceiveAsync(entity.CommandTopic!, entity.PayloadPress, retain: true);
        Assert.AreEqual(0, commandCount);
        Assert.HasCount(0, mqtt.Publications);

        await mqtt.ReceiveAsync(entity.CommandTopic!, entity.PayloadPress);
        Assert.AreEqual(1, commandCount);
    }

    /// <summary>
    /// Verifies that disposed switches and buttons unsubscribe and ignore messages already dispatched before disposal.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task DisposedEntityIgnoresCommands()
    {
        var mqtt = new RecordingMqttClient();
        var device = new HaDevice("test", "device", "Test");
        using var switchEntity = new HaSwitch("test_switch", "Switch", device, mqtt);
        using var buttonEntity = new HaButton("test_button", "Button", device, mqtt);
        var switchCommands = new List<bool>();
        var buttonCommandCount = 0;
        switchEntity.SwitchCommandReceived += e =>
        {
            switchCommands.Add(e.CommandValue);
            return Task.CompletedTask;
        };
        buttonEntity.ButtonCommandReceived += _ =>
        {
            buttonCommandCount++;
            return Task.CompletedTask;
        };
        await switchEntity.PublishAsync(true);
        await buttonEntity.PublishAsync(true);
        await mqtt.ReceiveAsync(switchEntity.CommandTopic!, switchEntity.PayloadOn);
        await mqtt.ReceiveAsync(buttonEntity.CommandTopic!, buttonEntity.PayloadPress);
        CollectionAssert.AreEqual(new[] { true }, switchCommands.ToArray());
        Assert.AreEqual(1, buttonCommandCount);
        Assert.IsTrue(switchEntity.IsChecked);

        var pendingSwitchCommand = mqtt.CaptureDelivery(switchEntity.CommandTopic!, switchEntity.PayloadOff);
        var pendingButtonCommand = mqtt.CaptureDelivery(buttonEntity.CommandTopic!, buttonEntity.PayloadPress);
        switchEntity.Dispose();
        buttonEntity.Dispose();
        CollectionAssert.AreEquivalent(new[] { switchEntity.CommandTopic, buttonEntity.CommandTopic }, mqtt.Unsubscriptions.ToArray());
        mqtt.Publications.Clear();

        await mqtt.ReceiveAsync(switchEntity.CommandTopic!, switchEntity.PayloadOff);
        await mqtt.ReceiveAsync(buttonEntity.CommandTopic!, buttonEntity.PayloadPress);
        await pendingSwitchCommand();
        await pendingButtonCommand();
        CollectionAssert.AreEqual(new[] { true }, switchCommands.ToArray());
        Assert.AreEqual(1, buttonCommandCount);
        Assert.IsTrue(switchEntity.IsChecked);
        Assert.HasCount(0, mqtt.Publications);
    }

    /// <summary>
    /// Verifies that a failed switch command handler releases the command-processing guard and permits subsequent state updates and commands.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task SwitchCommandProcessingResetAfterException()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaSwitch("test_switch", "Test", new HaDevice("test", "device", "Test"), mqtt);
        var commands = new List<bool>();
        Func<SwitchCommandReceivedEventArgs, Task> failingHandler = _ =>
        {
            Assert.IsTrue(entity.IsCommandProcessingActive);
            return Task.FromException(new InvalidOperationException("Simulated command failure."));
        };
        entity.SwitchCommandReceived += failingHandler;
        await entity.PublishAsync(true);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => mqtt.ReceiveAsync(entity.CommandTopic!, entity.PayloadOn));
        Assert.IsFalse(entity.IsCommandProcessingActive);
        Assert.IsTrue(entity.IsChecked);
        entity.IsChecked = false;
        Assert.IsFalse(entity.IsChecked, "Model state updates must not remain blocked after a command failure.");

        entity.SwitchCommandReceived -= failingHandler;
        entity.SwitchCommandReceived += e =>
        {
            Assert.IsTrue(entity.IsCommandProcessingActive);
            commands.Add(e.CommandValue);
            return Task.CompletedTask;
        };
        mqtt.Publications.Clear();
        await mqtt.ReceiveAsync(entity.CommandTopic!, entity.PayloadOn);
        CollectionAssert.AreEqual(new[] { true }, commands.ToArray());
        Assert.IsTrue(entity.IsChecked);
        Assert.IsFalse(entity.IsCommandProcessingActive);
        AssertStatePublication(mqtt, entity, entity.StateOn);
    }

    /// <summary>
    /// Verifies that discovery and an unchanged sensor state are republished after reconnect, including reconnect without a disconnect notification.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task EntityRepublishedAfterReconnect()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaSensor<int>("test_sensor", "Test", new HaDevice("test", "device", "Test"), mqtt, null);
        entity.Value = 42;
        await PublishUntilIdleAsync(entity, mqtt);

        // Simulate a fast reconnect without a preceding disconnect notification.
        await mqtt.SetConnectionStateAsync(true);
        Assert.IsTrue(entity.IsStateOutdated);
        entity.Value = 42;
        await entity.SendStateAsync();
        AssertDiscoveryAndStatePublication(mqtt, entity, "42");
        await PublishUntilIdleAsync(entity, mqtt);

        await mqtt.SetConnectionStateAsync(false);
        await mqtt.SetConnectionStateAsync(true);
        Assert.IsTrue(entity.IsStateOutdated);
        entity.Value = 42;
        await entity.SendStateAsync();
        AssertDiscoveryAndStatePublication(mqtt, entity, "42");
    }

    /// <summary>
    /// Verifies that Home Assistant online notifications trigger fresh discovery and state publications even without a preceding offline notification.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task EntityRepublishedAfterHomeAssistantRestart()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaSensor<int>("test_sensor", "Test", new HaDevice("test", "device", "Test"), mqtt, null);
        entity.Value = 42;
        await PublishUntilIdleAsync(entity, mqtt);

        await mqtt.SetHomeAssistantAvailabilityAsync(true);
        Assert.IsTrue(entity.IsStateOutdated);
        entity.Value = 42;
        await entity.SendStateAsync();
        AssertDiscoveryAndStatePublication(mqtt, entity, "42");
        await PublishUntilIdleAsync(entity, mqtt);

        await mqtt.SetHomeAssistantAvailabilityAsync(false);
        await mqtt.SetHomeAssistantAvailabilityAsync(true);
        Assert.IsTrue(entity.IsStateOutdated);
        entity.Value = 42;
        await entity.SendStateAsync();
        AssertDiscoveryAndStatePublication(mqtt, entity, "42");
    }

    /// <summary>
    /// Verifies that a failed state publication remains outdated, is retried on the next update, and stops being retried after success.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task FailedStatePublicationRetried()
    {
        var mqtt = new RecordingMqttClient();
        using var entity = new HaSensor<int>("test_sensor", "Test", new HaDevice("test", "device", "Test"), mqtt, null);
        entity.Value = 42;
        await PublishUntilIdleAsync(entity, mqtt);

        entity.Value = 43;
        mqtt.FailNextPublicationOnTopic = entity.StateTopic;
        await entity.SendStateAsync();
        AssertStatePublication(mqtt, entity, "43");
        Assert.IsNull(mqtt.FailNextPublicationOnTopic, "The simulated failure was not consumed.");
        Assert.IsTrue(entity.IsStateOutdated);

        mqtt.Publications.Clear();
        await entity.SendStateAsync();
        AssertStatePublication(mqtt, entity, "43");
        Assert.IsFalse(entity.IsStateOutdated);

        mqtt.Publications.Clear();
        await entity.SendStateAsync();
        Assert.HasCount(0, mqtt.Publications);
    }

    #endregion

    #region Private Methods

    private static async Task PublishUntilIdleAsync(HaEntityBase entity, RecordingMqttClient mqtt)
    {
        // Exhaust the initial automatic publication window before testing later updates.
        for (var i = 0; i < 10; i++)
        {
            mqtt.Publications.Clear();
            await entity.SendStateAsync();
            if (mqtt.Publications.Count == 0)
                return;
        }

        Assert.Fail("An unchanged entity did not stop publishing during the initial update window.");
    }

    private static void AssertDiscoveryAndStatePublication(RecordingMqttClient mqtt, HaEntityBase entity, string expectedState)
    {
        var discoveries = mqtt.Publications.Where(p => p.Topic == entity.ConfigTopic).ToArray();
        Assert.HasCount(1, discoveries);
        Assert.IsNotNull(discoveries[0].Payload);
        AssertStatePublication(mqtt, entity, expectedState);
    }

    private static void AssertStatePublication(RecordingMqttClient mqtt, HaEntityBase entity, string expectedState)
    {
        var states = mqtt.Publications.Where(p => p.Topic == entity.StateTopic).ToArray();
        Assert.HasCount(1, states);
        Assert.AreEqual(expectedState, states[0].Payload);
    }

    #endregion

    #region Test Classes

    #endregion
}
