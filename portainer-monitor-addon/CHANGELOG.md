## Changelog 🚀
### 1.3.4
 - Update base image
 - Update `Serilog.Sinks.Console` to v6.1.2
 - Update `YamlDotNet` to v18.1.1
 - Improved MQTT communication and reconnect handling
 - Improved addon shutdown handling
 - Improved container command handling
 - Minor fixes and stability improvements
 - Mark entities as unavailable on unexpected addon termination

### 1.3.3
 - Update base image
 - Update `RestSharp` to v114.1.0
 - Update `ConsoleAppFramework` to v5.8.1
 - Improved log output formatting

### 1.3.2
 - Update base image to v3.24
 - Update `YamlDotNet` to v18.1.0

### 1.3.1
 - Update `YamlDotNet` to v18.0.0
 - Update base image
 - Handle `token` and `secret` as `password` instead of normal string inside configuration
 - Add `id` validation inside configuration

### 1.3.0
 - Dropped support for the deprecated `armv7` architecture (see:[Deprecating 32-bit systems](https://community.home-assistant.io/t/deprecating-core-and-supervised-installation-methods-and-32-bit-systems/893617))
 - Improved cleanup after dependency installation to reduce Docker image size
 - Update of dependencies

### 1.2.3
- Fixed a problem with graceful shutdown that could leave behind inactive entities

### 1.2.2
- Fixed edge case during recreate of stack that could lead into dead entities
- Update of dependencies

### 1.2.1
- Fixed edge case during recreate of container or stack that could lead into dead entities
- Adjustment in agent endpoints logs
- Improved parsing for API version information
- Improved performance and resource usage

### 1.2.0
- Add support for direct `Portainer Agent` connection
- Limit Portainer API `system/version` requests for update checks to prevent `GitHub API rate limit exceeded`, since on each request Portainer will get the latest version info via GitHub API

### 1.1.1
- Improved perfomance for resource monitoring
- Update of icon for container CPU usage sensor
- Update format of logs for better identification of host, endpoint and container

### 1.1.0
- Add container resource monitoring for `CPU usage`, `RAM usage`, `Download` and `Upload`
- Add options to enable/disable container `commands (start, stop...)`, `state monitoring`, `CPU monitoring`, `RAM monitoring` and `network monitoring`
- Fixed error in standalone addon startup due to missing HA Supervisor API

### 1.0.12
- Fixed docker version sensor

### 1.0.11
- Fixed possible `BadRequest` API errors on `Start`, `Stop`, `Pause` and `Restart` command execution
- Fixed Portainer update state
- Adjustment of log levels for container commands

### 1.0.10
- Fixed unintended container command execution

### 1.0.9
- Improved internal handling for MQTT and HA online/offline notifications
- Improved log clarity by removing unavailable containers/endpoints before adding the new ones

### 1.0.8
- Implement per host and endpoint availability
- Refactoring and performance improvements

### 1.0.7
- Fixed unintended cyclic entity state updates
- Improved handling for unavailable Portainer host
- Improved start/stop toggle handling

### 1.0.6
- Fixed unavailable entities after HA soft restart

### 1.0.5
- Improved HA entity label naming

### 1.0.4
- Add Sensors with amount of `running`, `stopped`, `paused` and `total` containers per Endpoint

### 1.0.3
- Update sensor, switch and button icons

### 1.0.2
- Add `Docker Version` sensor for each Endpoint
- Changed update label of Portainer update sensor from `Update Available` to `Update`
- Improved removal of MQTT entities on addon stop

### 1.0.1
- Fixed value type error inside Portainer Endpoint API

### 1.0.0
- Initial release
