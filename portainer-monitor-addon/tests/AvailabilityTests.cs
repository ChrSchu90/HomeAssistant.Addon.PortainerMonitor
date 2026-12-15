namespace HomeAssistant.Addon.PortainerMonitor.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HomeAssistant.Addon.PortainerMonitor.AddonModels;
using HomeAssistant.Addon.PortainerMonitor.Mqtt;
using HomeAssistant.Addon.PortainerMonitor.Mqtt.HaEntities;
using HomeAssistant.Addon.PortainerMonitor.Portainer;
using HomeAssistant.Addon.PortainerMonitor.Portainer.DTO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MQTTnet.Protocol;

/// <summary>
/// Tests application availability and entity revocation.
/// </summary>
[TestClass]
public sealed class AvailabilityTests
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
    /// Verifies that Portainer host, endpoint and container discovery retain their existing availability topics and require application availability.
    /// </summary>
    [TestMethod]
    public async Task PortainerEntityAvailability()
    {
        var mqtt = new RecordingMqttClient();
        var config = new PortainerConfig
        {
            Id = "portainer",
            Token = "test",
            ContainerCpuMonitoring = false,
            ContainerRamMonitoring = false,
            ContainerNetworkMonitoring = false
        };
        using var api = new PortainerApi(config);
        using var host = new PortainerHostModel(config, api, mqtt, "ptmt", "Test");
        using var endpoint = new PortainerEndpointModel(host, new PortainerEndpoint { Id = 1, Name = "local" }, new EndpointApiWrapper(api, 1));
        using var container = new DockerContainerModel<PortainerHostModel>(endpoint, new DockerContainer { Id = "container" }, "test");

        await AssertDiscoveryAvailabilityAsync(host, mqtt, 6, ModelBase.ApplicationAvailabilityTopic, host.Availability!.Topic);
        await AssertDiscoveryAvailabilityAsync(endpoint, mqtt, 5, ModelBase.ApplicationAvailabilityTopic, host.Availability!.Topic, endpoint.Availability!.Topic);
        await AssertDiscoveryAvailabilityAsync(container, mqtt, 4, ModelBase.ApplicationAvailabilityTopic, host.Availability!.Topic, endpoint.Availability!.Topic);
    }

    /// <summary>
    /// Verifies that direct agent endpoint and container discovery require application and endpoint availability without a Portainer host topic.
    /// </summary>
    [TestMethod]
    public async Task AgentEntityAvailability()
    {
        var mqtt = new RecordingMqttClient();
        var config = new AgentConfig
        {
            Id = "agent",
            ContainerCpuMonitoring = false,
            ContainerRamMonitoring = false,
            ContainerNetworkMonitoring = false
        };
        using var host = new AgentHostModel(config, new StubAgentApi(), mqtt, "ptmt", "Test");
        using var container = new DockerContainerModel<AgentHostModel>(host.EndpointModel, new DockerContainer { Id = "container" }, "test");

        await AssertDiscoveryAvailabilityAsync(host.EndpointModel, mqtt, 5, ModelBase.ApplicationAvailabilityTopic, host.EndpointModel.Availability!.Topic);
        await AssertDiscoveryAvailabilityAsync(container, mqtt, 4, ModelBase.ApplicationAvailabilityTopic, host.EndpointModel.Availability!.Topic);
    }

    /// <summary>
    /// Verifies that disposing a Home Assistant entity deletes its discovery, state and command topics with retained QoS 1 messages.
    /// </summary>
    [TestMethod]
    public void EntityRevocationUsesRetainedQosOne()
    {
        var mqtt = new RecordingMqttClient();
        var entity = new HaSwitch("test_switch", "Test", new HaDevice("test", "device", "Test"), mqtt);
        var expectedTopics = new[] { entity.ConfigTopic, entity.StateTopic, entity.CommandTopic };
        entity.Dispose();

        CollectionAssert.AreEquivalent(expectedTopics, mqtt.Publications.Select(p => p.Topic).ToArray());
        Assert.IsTrue(mqtt.Publications.All(p => p.Payload == null && p.Level == MqttQualityOfServiceLevel.AtLeastOnce && p.Retain));
        CollectionAssert.AreEqual(new[] { entity.CommandTopic }, mqtt.Unsubscriptions.ToArray());
    }

    /// <summary>
    /// Verifies that disposing a model removes its own availability topic without clearing the shared application availability.
    /// </summary>
    [TestMethod]
    public void ModelRevocationPreservesApplicationAvailability()
    {
        var mqtt = new RecordingMqttClient();
        var config = new PortainerConfig { Id = "portainer", Token = "test" };
        using var api = new PortainerApi(config);
        var host = new PortainerHostModel(config, api, mqtt, "ptmt", "Test");
        var topic = host.Availability!.Topic;
        host.Dispose();

        var deletion = mqtt.Publications.Single(p => p.Topic == topic);
        Assert.IsNull(deletion.Payload);
        Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, deletion.Level);
        Assert.IsTrue(deletion.Retain);
        Assert.DoesNotContain(p => p.Topic == ModelBase.ApplicationAvailabilityTopic, mqtt.Publications);
    }

    /// <summary>
    /// Verifies that model availability is republished after reconnect even when no preceding disconnect notification was received.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task AvailabilityRepublishedAfterReconnect()
    {
        var mqtt = new RecordingMqttClient();
        var config = new PortainerConfig { Id = "portainer", Token = "test" };
        using var api = new PortainerApi(config);
        using var host = new PortainerHostModel(config, api, mqtt, "ptmt", "Test");
        var topic = host.Availability!.Topic;

        await host.OnUpdateStatesCompletedAsync(false, true);
        AssertAvailabilityPublication(mqtt, topic, HaAvailability.IsAvailable);

        mqtt.Publications.Clear();
        await host.OnUpdateStatesCompletedAsync(false, true);
        Assert.DoesNotContain(p => p.Topic == topic, mqtt.Publications);

        // A fast reconnect can be reported without a preceding disconnect notification.
        mqtt.Publications.Clear();
        await mqtt.SetConnectionStateAsync(true);
        await host.OnUpdateStatesCompletedAsync(false, true);
        AssertAvailabilityPublication(mqtt, topic, HaAvailability.IsAvailable);

        mqtt.Publications.Clear();
        await mqtt.SetConnectionStateAsync(false);
        AssertAvailabilityPublication(mqtt, topic, HaAvailability.IsUnavailable);

        mqtt.Publications.Clear();
        await mqtt.SetConnectionStateAsync(true);
        await host.OnUpdateStatesCompletedAsync(false, true);
        AssertAvailabilityPublication(mqtt, topic, HaAvailability.IsAvailable);

        mqtt.Publications.Clear();
        await host.OnUpdateStatesCompletedAsync(false, true);
        Assert.DoesNotContain(p => p.Topic == topic, mqtt.Publications);
    }

    /// <summary>
    /// Verifies that a failed availability publication is retried and that unchanged availability is not republished after a successful retry.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task AvailabilityPublishRetriedAfterFailure()
    {
        var mqtt = new RecordingMqttClient();
        var config = new PortainerConfig { Id = "portainer", Token = "test" };
        using var api = new PortainerApi(config);
        using var host = new PortainerHostModel(config, api, mqtt, "ptmt", "Test");
        var topic = host.Availability!.Topic;
        mqtt.FailNextPublicationOnTopic = topic;

        await host.OnUpdateStatesCompletedAsync(false, true);
        AssertAvailabilityPublication(mqtt, topic, HaAvailability.IsAvailable);
        Assert.IsNull(mqtt.FailNextPublicationOnTopic, "The simulated failure was not consumed.");

        mqtt.Publications.Clear();
        await host.OnUpdateStatesCompletedAsync(false, true);
        AssertAvailabilityPublication(mqtt, topic, HaAvailability.IsAvailable);

        mqtt.Publications.Clear();
        await host.OnUpdateStatesCompletedAsync(false, true);
        Assert.DoesNotContain(p => p.Topic == topic, mqtt.Publications);
    }

    #endregion

    #region Private Methods

    private static void AssertAvailabilityPublication(RecordingMqttClient mqtt, string topic, string expectedPayload)
    {
        var publications = mqtt.Publications.Where(p => p.Topic == topic).ToArray();
        Assert.HasCount(1, publications);
        Assert.AreEqual(expectedPayload, publications[0].Payload);
        Assert.IsTrue(publications[0].Retain);
    }

    private static async Task AssertDiscoveryAvailabilityAsync(ModelBase model, RecordingMqttClient mqtt, int expectedCount, params string[] expectedTopics)
    {
        mqtt.Publications.Clear();
        await model.OnUpdateStatesCompletedAsync(true, true);

        var configurations = mqtt.Publications.Where(p => p.Topic.EndsWith("/config", StringComparison.Ordinal)).ToArray();
        Assert.HasCount(expectedCount, configurations);
        foreach (var publication in configurations)
        {
            Assert.IsNotNull(publication.Payload);
            using var document = JsonDocument.Parse(publication.Payload!);
            var root = document.RootElement;
            Assert.AreEqual(HaAvailability.ModeAll, root.GetProperty("availability_mode").GetString());
            var availabilities = root.GetProperty("availability").EnumerateArray().ToArray();
            CollectionAssert.AreEquivalent(expectedTopics, availabilities.Select(a => a.GetProperty("topic").GetString()).ToArray());
            foreach (var availability in availabilities)
            {
                Assert.AreEqual(HaAvailability.IsAvailable, availability.GetProperty("payload_available").GetString());
                Assert.AreEqual(HaAvailability.IsUnavailable, availability.GetProperty("payload_not_available").GetString());
            }
        }
    }

    #endregion

    #region Test Classes

    private sealed class StubAgentApi : IAgentApi
    {
        #region Static Fields

        #endregion

        #region Private Fields

        #endregion

        #region Constructors

        #endregion

        #region Properties

        /// <inheritdoc />
        public string DisplayName => "Agent";

        /// <inheritdoc />
        public string ID => "agent";

        #endregion

        #region Public Methods

        /// <inheritdoc />
        public Task<Version?> GetAgentVersionAsync() => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<DockerVersionInfo?> GetDockerVersionInfoAsync() => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<DockerContainer[]?> GetAllContainersAsync(bool all = true) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<ContainerStats?> GetContainerStatsAsync(string containerId) => throw new NotSupportedException();

        /// <inheritdoc />
        public IAsyncEnumerable<ContainerStats> GetContainerStatsStreamAsync(string containerId, CancellationToken ct = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<bool> StartContainerAsync(string containerId) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<bool> StopContainerAsync(string containerId) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<bool> PauseContainerAsync(string containerId) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<bool> UnpauseContainerAsync(string containerId) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<bool> RestartContainerAsync(string containerId, ushort killTimeout = 30) => throw new NotSupportedException();

        #endregion

        #region Private Methods

        #endregion
    }

    #endregion
}
