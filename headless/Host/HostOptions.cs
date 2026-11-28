using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using Argus.Simulation.Core;

namespace Argus.Simulation.Host
{
    public sealed class HostOptions
    {
        public const string EndpointVariable = "ARGUS_BASILISK_ENDPOINT";
        public const string DefaultEndpoint = "127.0.0.1:50051";

        // The state stream to Unity (CON-1, Argus.Contracts/README.md Endpoints).
        public const string StreamEndpointVariable = "ARGUS_STREAM_ENDPOINT";
        public const string DefaultStreamEndpoint = "127.0.0.1:50052";
        public const string StreamRateVariable = "ARGUS_STREAM_RATE_HZ";
        public const double DefaultStreamRateHz = 10.0;

        // The controller gateway (CON-3, HOST-6).
        public const string GatewayEndpointVariable = "ARGUS_GATEWAY_ENDPOINT";
        public const string DefaultGatewayEndpoint = "127.0.0.1:50053";

        // How long an owner-stepped step waits for the authority holder's command (HOST-6).
        public const double DefaultCommandWindowMilliseconds = 50.0;
        public const double MaximumCommandWindowMilliseconds = 10_000.0;

        // The stream's send timer (PeriodicTimer) takes whole milliseconds, from 1 ms to
        // uint.MaxValue - 1 ms, so the rate is at most 1000 Hz and at least one send per 49.7 days.
        public const double MaximumStreamRateHz = 1000.0;
        private const double MaximumStreamPeriodMilliseconds = uint.MaxValue - 1.0;

        // The checked-in P0 run file, copied next to the host binary.
        public static readonly string DefaultRunConfigurationPath =
            Path.Combine(AppContext.BaseDirectory, "runs", "p0-default.json");

        public const string Usage =
            "Usage: Argus.Simulation.Host [--duration-s <seconds>] [--real-time-factor <factor>] " +
            "[--basilisk-endpoint <host:port>] [--run-config <path>] [--record <dir>] " +
            "[--stream-endpoint <host:port>] [--stream-rate-hz <hz>] [--gateway-endpoint <host:port>] " +
            "[--step-driver host|controller] [--command-window-ms <ms>] [--start-basilisk [--basilisk-dir <dir>]] " +
            "[--stop-on-stdin-eof] [--validate]\n" +
            "       Argus.Simulation.Host --replay <run dir> [--replay-speed <factor>] " +
            "[--stream-endpoint <host:port>] [--stream-rate-hz <hz>] [--stop-on-stdin-eof]\n" +
            "  --duration-s         Simulated seconds to run (default 60).\n" +
            "  --real-time-factor   0 runs unpaced (default); above 0 Basilisk paces each step.\n" +
            "  --basilisk-endpoint  Basilisk service (default $" + EndpointVariable + ", then " + DefaultEndpoint + ").\n" +
            "  --start-basilisk     Start the Basilisk service on that endpoint for this run and stop it when the host exits,\n" +
            "                       unless one is already listening there. Needs Argus.Basilisk/.venv (uv sync).\n" +
            "  --basilisk-dir       The Argus.Basilisk directory --start-basilisk runs (default: found above the host or the\n" +
            "                       current directory).\n" +
            "  --run-config         Run configuration file (default runs/p0-default.json).\n" +
            "  --record             Write dataset v1 under this directory, one <run_id>_<segment> folder per run (default: no recording).\n" +
            "  --stream-endpoint    Loopback address the state stream to Unity listens on (default $" + StreamEndpointVariable + ", then " + DefaultStreamEndpoint + ").\n" +
            "  --stream-rate-hz     Most state-stream sends per second of wall-clock time, per client (default $" + StreamRateVariable + ", then 10).\n" +
            "  --gateway-endpoint   Loopback address the controller gateway listens on (default $" + GatewayEndpointVariable + ", then " + DefaultGatewayEndpoint + ").\n" +
            "  --step-driver        host (default): the host steps, and the authority holder submits each step's command;\n" +
            "                       controller: lockstep, the authority holder steps the run.\n" +
            "  --command-window-ms  When the host steps and a controller holds authority, how long each step waits for its\n" +
            "                       command, in wall-clock ms (default 50; a paced run waits at most half a step).\n" +
            "  --replay             Replay one recorded run directory (<run_id>_<segment>, as --record writes it) over the state stream,\n" +
            "                       with no Basilisk service, gateway or controller; takes none of the live-run options above.\n" +
            "  --replay-speed       Replay pace as a multiple of recorded simulation time, above 0 (default 1).\n" +
            "  --stop-on-stdin-eof  Stop the run, as Ctrl+C does, when standard input closes: for a launcher such as\n" +
            "                       Unity's HostLauncher, so the host never outlives it.\n" +
            "  --validate           Check the run file, its spacecraft profile and the kernel set's coverage of the run\n" +
            "                       (epochUtc to epochUtc + --duration-s), print the result and exit: 0 valid, 2 not.\n" +
            "                       Starts and connects to nothing.";

        // The options that take no value.
        private static readonly string[] Flags = { "--start-basilisk", "--stop-on-stdin-eof", "--validate" };

        // The options that configure a live run, which a replay rejects.
        private static readonly string[] LiveRunOptions =
            { "--duration-s", "--real-time-factor", "--basilisk-endpoint", "--run-config", "--record", "--start-basilisk", "--basilisk-dir", "--validate",
              "--gateway-endpoint", "--step-driver", "--command-window-ms" };

        private HostOptions(
            double durationSeconds,
            double realTimeFactor,
            Uri basiliskAddress,
            string runConfigurationPath,
            string recordDirectory,
            IPEndPoint streamEndpoint,
            double streamRateHz,
            TimeSpan streamPeriod,
            IPEndPoint gatewayEndpoint,
            StepDriver stepDriver,
            TimeSpan commandWindow,
            string replayDirectory,
            double replaySpeed,
            bool startBasilisk,
            string basiliskDirectory,
            bool stopOnStandardInputEnd,
            bool validateOnly)
        {
            DurationSeconds = durationSeconds;
            RealTimeFactor = realTimeFactor;
            BasiliskAddress = basiliskAddress;
            RunConfigurationPath = runConfigurationPath;
            RecordDirectory = recordDirectory;
            StreamEndpoint = streamEndpoint;
            StreamRateHz = streamRateHz;
            StreamPeriod = streamPeriod;
            GatewayEndpoint = gatewayEndpoint;
            StepDriver = stepDriver;
            CommandWindow = commandWindow;
            ReplayDirectory = replayDirectory;
            ReplaySpeed = replaySpeed;
            StartBasilisk = startBasilisk;
            BasiliskDirectory = basiliskDirectory;
            StopOnStandardInputEnd = stopOnStandardInputEnd;
            ValidateOnly = validateOnly;
        }

        public double DurationSeconds { get; }
        public double RealTimeFactor { get; }
        public Uri BasiliskAddress { get; }
        public string RunConfigurationPath { get; }

        // Null when the run is not recorded.
        public string RecordDirectory { get; }

        // A loopback address: v1 serves the stream to this machine only, in cleartext h2c.
        public IPEndPoint StreamEndpoint { get; }

        // Finite and positive; it paces delivery only, never physics or sensor sampling.
        public double StreamRateHz { get; }

        // The least time between two sends to one client: 1 / StreamRateHz rounded up to whole
        // milliseconds, so a client never receives faster than StreamRateHz.
        public TimeSpan StreamPeriod { get; }

        // A loopback address, as the stream's (Argus.Contracts/README.md Endpoints).
        public IPEndPoint GatewayEndpoint { get; }

        // Who steps the run: the host, or the controller holding authority (lockstep).
        public StepDriver StepDriver { get; }

        // How long an owner-stepped step waits for the holder's command, before a paced run's cap.
        public TimeSpan CommandWindow { get; }

        // Null for a live run; otherwise the recorded run directory the host replays (HOST-7).
        public string ReplayDirectory { get; }

        // Finite and above 0: wall-clock seconds per recorded simulation second is 1 / ReplaySpeed.
        public double ReplaySpeed { get; }

        // True when the host starts the Basilisk service itself (BasiliskServiceProcess).
        public bool StartBasilisk { get; }

        // Null to search for Argus.Basilisk above the host and the current directory.
        public string BasiliskDirectory { get; }

        // True when the run stops once standard input reaches end of file.
        public bool StopOnStandardInputEnd { get; }

        // True when the host only checks the run file and exits (--validate).
        public bool ValidateOnly { get; }

        // Each endpoint and the stream rate come from the flag, then the environment, then the
        // default.
        public static bool TryParse(string[] args, out HostOptions options, out string error)
        {
            options = null;
            double durationSeconds = 60.0;
            double realTimeFactor = 0.0;
            string endpoint = null;
            string runConfigurationPath = DefaultRunConfigurationPath;
            string recordDirectory = null;
            string streamEndpoint = null;
            string streamRate = null;
            string gatewayEndpoint = null;
            StepDriver stepDriver = StepDriver.Host;
            double commandWindowMilliseconds = DefaultCommandWindowMilliseconds;
            string replayDirectory = null;
            double replaySpeed = 1.0;
            string basiliskDirectory = null;
            HashSet<string> given = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < args.Length; i++)
            {
                string name = args[i];
                given.Add(name);
                if (Array.IndexOf(Flags, name) >= 0)
                {
                    continue;
                }

                if (i + 1 >= args.Length)
                {
                    error = $"Missing value for {name}.";
                    return false;
                }

                string value = args[++i];
                switch (name)
                {
                    case "--duration-s":
                        if (!TryParseDouble(value, out durationSeconds) || durationSeconds <= 0.0)
                        {
                            error = "--duration-s must be a positive number.";
                            return false;
                        }

                        break;
                    case "--real-time-factor":
                        if (!TryParseDouble(value, out realTimeFactor) || realTimeFactor < 0.0)
                        {
                            error = "--real-time-factor must be a non-negative number.";
                            return false;
                        }

                        break;
                    case "--basilisk-endpoint":
                        endpoint = value;
                        break;
                    case "--run-config":
                        if (string.IsNullOrWhiteSpace(value))
                        {
                            error = "--run-config must be a file path.";
                            return false;
                        }

                        runConfigurationPath = value;
                        break;
                    case "--record":
                        if (string.IsNullOrWhiteSpace(value))
                        {
                            error = "--record must be a directory path.";
                            return false;
                        }

                        recordDirectory = value;
                        break;
                    case "--stream-endpoint":
                        streamEndpoint = value;
                        break;
                    case "--stream-rate-hz":
                        streamRate = value;
                        break;
                    case "--gateway-endpoint":
                        gatewayEndpoint = value;
                        break;
                    case "--step-driver":
                        if (value == "host")
                        {
                            stepDriver = StepDriver.Host;
                        }
                        else if (value == "controller")
                        {
                            stepDriver = StepDriver.Controller;
                        }
                        else
                        {
                            error = "--step-driver must be host or controller.";
                            return false;
                        }

                        break;
                    case "--command-window-ms":
                        if (!TryParseDouble(value, out commandWindowMilliseconds) ||
                            commandWindowMilliseconds < 0.0 ||
                            commandWindowMilliseconds > MaximumCommandWindowMilliseconds)
                        {
                            error = $"--command-window-ms must be a number of milliseconds from 0 to {MaximumCommandWindowMilliseconds:R}.";
                            return false;
                        }

                        break;
                    case "--replay":
                        if (string.IsNullOrWhiteSpace(value))
                        {
                            error = "--replay must be a directory path.";
                            return false;
                        }

                        replayDirectory = value;
                        break;
                    case "--basilisk-dir":
                        if (string.IsNullOrWhiteSpace(value))
                        {
                            error = "--basilisk-dir must be a directory path.";
                            return false;
                        }

                        basiliskDirectory = value;
                        break;
                    case "--replay-speed":
                        if (!TryParseDouble(value, out replaySpeed) || replaySpeed <= 0.0)
                        {
                            error = "--replay-speed must be a number above 0.";
                            return false;
                        }

                        break;
                    default:
                        error = $"Unknown option {name}.";
                        return false;
                }
            }

            if (replayDirectory != null)
            {
                foreach (string option in LiveRunOptions)
                {
                    if (given.Contains(option))
                    {
                        error = $"{option} configures a live run; a replay (--replay) takes none.";
                        return false;
                    }
                }
            }
            else if (given.Contains("--replay-speed"))
            {
                error = "--replay-speed needs --replay.";
                return false;
            }
            else if (given.Contains("--basilisk-dir") && !given.Contains("--start-basilisk"))
            {
                error = "--basilisk-dir needs --start-basilisk.";
                return false;
            }

            endpoint = FirstSet(endpoint, EndpointVariable, DefaultEndpoint);
            if (!TryParseEndpoint(endpoint, out Uri address))
            {
                error = $"The Basilisk endpoint must be host:port with port 1-65535, got '{endpoint}'.";
                return false;
            }

            streamEndpoint = FirstSet(streamEndpoint, StreamEndpointVariable, DefaultStreamEndpoint);
            if (!TryParseEndpoint(streamEndpoint, out Uri streamAddress) || !TryLoopback(streamAddress, out IPEndPoint stream))
            {
                error = $"The stream endpoint must be a loopback host:port with port 1-65535, got '{streamEndpoint}'.";
                return false;
            }

            streamRate = FirstSet(streamRate, StreamRateVariable, null);
            double streamRateHz = DefaultStreamRateHz;
            if ((streamRate != null && !TryParseDouble(streamRate, out streamRateHz)) ||
                !TryStreamPeriod(streamRateHz, out TimeSpan streamPeriod))
            {
                error = "--stream-rate-hz (or $" + StreamRateVariable + ") must be a number of Hz above 0 and at most " +
                    $"{MaximumStreamRateHz:R}, at least one send per 49.7 days, got '{streamRate}'.";
                return false;
            }

            gatewayEndpoint = FirstSet(gatewayEndpoint, GatewayEndpointVariable, DefaultGatewayEndpoint);
            if (!TryParseEndpoint(gatewayEndpoint, out Uri gatewayAddress) || !TryLoopback(gatewayAddress, out IPEndPoint gateway))
            {
                error = $"The gateway endpoint must be a loopback host:port with port 1-65535, got '{gatewayEndpoint}'.";
                return false;
            }

            options = new HostOptions(
                durationSeconds,
                realTimeFactor,
                address,
                runConfigurationPath,
                recordDirectory,
                stream,
                streamRateHz,
                streamPeriod,
                gateway,
                stepDriver,
                TimeSpan.FromMilliseconds(commandWindowMilliseconds),
                replayDirectory,
                replaySpeed,
                given.Contains("--start-basilisk"),
                basiliskDirectory,
                given.Contains("--stop-on-stdin-eof"),
                given.Contains("--validate"));
            error = null;
            return true;
        }

        // The send period of a rate, rounded up to whole milliseconds; false for a rate the timer
        // cannot keep.
        internal static bool TryStreamPeriod(double rateHz, out TimeSpan period)
        {
            period = default;
            if (!(rateHz > 0.0) || rateHz > MaximumStreamRateHz)
            {
                return false;
            }

            double milliseconds = Math.Ceiling(1000.0 / rateHz);
            if (milliseconds > MaximumStreamPeriodMilliseconds)
            {
                return false;
            }

            period = TimeSpan.FromMilliseconds(milliseconds);
            return true;
        }

        // The flag's value, else the environment variable's, else the default.
        private static string FirstSet(string flag, string variable, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(flag))
            {
                return flag;
            }

            string environment = Environment.GetEnvironmentVariable(variable);
            return string.IsNullOrWhiteSpace(environment) ? fallback : environment;
        }

        // Bare host:port, or [ipv6]:port, with no scheme or path (Argus.Contracts/README.md Endpoints).
        private static bool TryParseEndpoint(string endpoint, out Uri address) =>
            Uri.TryCreate("http://" + endpoint, UriKind.Absolute, out address) &&
            HasExplicitPort(endpoint) &&
            address.Port >= 1 &&
            address.AbsolutePath == "/" &&
            string.IsNullOrEmpty(address.Query);

        // localhost or a loopback IP address; the host never serves another interface in v1.
        private static bool TryLoopback(Uri address, out IPEndPoint endpoint)
        {
            endpoint = null;
            IPAddress ip = string.Equals(address.Host, "localhost", StringComparison.OrdinalIgnoreCase)
                ? IPAddress.Loopback
                : IPAddress.TryParse(address.DnsSafeHost, out IPAddress parsed) ? parsed : null;
            if (ip == null || !IPAddress.IsLoopback(ip))
            {
                return false;
            }

            endpoint = new IPEndPoint(ip, address.Port);
            return true;
        }

        // host:port or [ipv6]:port, matching the service's parse_endpoint. Uri alone cannot tell an
        // explicit :80 from a missing port.
        private static bool HasExplicitPort(string endpoint)
        {
            int separator = endpoint.LastIndexOf(':');
            if (separator <= 0 || separator == endpoint.Length - 1)
            {
                return false;
            }

            if (endpoint[0] == '[' && endpoint[separator - 1] != ']')
            {
                return false;
            }

            for (int i = separator + 1; i < endpoint.Length; i++)
            {
                if (endpoint[i] < '0' || endpoint[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryParseDouble(string value, out double result) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) &&
            !double.IsNaN(result) &&
            !double.IsInfinity(result);
    }
}
