// Copyright 2025 Takuto Nakamura
//
//    Licensed under the Apache License, Version 2.0 (the "License");
//    you may not use this file except in compliance with the License.
//    You may obtain a copy of the License at
//
//        http://www.apache.org/licenses/LICENSE-2.0
//
//    Unless required by applicable law or agreed to in writing, software
//    distributed under the License is distributed on an "AS IS" BASIS,
//    WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
//    See the License for the specific language governing permissions and
//    limitations under the License.

using RunCat365.Properties;
using System.Diagnostics;
using System.Net.NetworkInformation;

namespace RunCat365
{
    struct NetworkInfo
    {
        internal float SentSpeed { get; set; }
        internal float ReceivedSpeed { get; set; }
    }

    internal static class NetworkInfoExtension
    {
        internal static List<string> GenerateIndicator(this NetworkInfo networkInfo)
        {
            return [
                TreeFormatter.CreateRoot($"{Strings.SystemInfo_Network}:"),
                TreeFormatter.CreateNode($"{Strings.SystemInfo_Sent}: {FormatSpeed(networkInfo.SentSpeed)}", false),
                TreeFormatter.CreateNode($"{Strings.SystemInfo_Received}: {FormatSpeed(networkInfo.ReceivedSpeed)}", true)
            ];
        }

        private static string FormatSpeed(float speedBytes)
        {
            return ((long)speedBytes).ToByteFormatted() + "/s";
        }
    }

    internal class NetworkRepository
    {
        private (string ID, long Sent, long Received, long Timestamp)? previousSample;

        private static bool IsValidNetworkInterface(NetworkInterface networkInterface)
        {
            if (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback) return false;
            if (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel) return false;
            if (networkInterface.OperationalStatus != OperationalStatus.Up) return false;

            var description = networkInterface.Description;
            if (description.Contains("vpn", StringComparison.OrdinalIgnoreCase)) return false;
            if (description.Contains("tap", StringComparison.OrdinalIgnoreCase)) return false;
            if (description.Contains("virtual", StringComparison.OrdinalIgnoreCase)) return false;
            if (description.Contains("tun", StringComparison.OrdinalIgnoreCase)) return false;

            return true;
        }

        internal NetworkInfo? Sample()
        {
            var baseline = previousSample;
            previousSample = null;
            var networkInterface = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(IsValidNetworkInterface);
            if (networkInterface is null) return null;

            var stats = networkInterface.GetIPStatistics();
            var current = (networkInterface.Id, Sent: stats.BytesSent, Received: stats.BytesReceived,
                Timestamp: Stopwatch.GetTimestamp());
            if (current.Sent < 0 || current.Received < 0) return null;
            previousSample = current;

            if (baseline is not { } previous ||
                !string.Equals(previous.ID, current.Id, StringComparison.OrdinalIgnoreCase) ||
                current.Sent < previous.Sent || current.Received < previous.Received)
            {
                return null;
            }

            var elapsedSeconds = Stopwatch.GetElapsedTime(previous.Timestamp, current.Timestamp).TotalSeconds;
            if (elapsedSeconds <= 0) return null;
            return new NetworkInfo
            {
                SentSpeed = (float)((current.Sent - previous.Sent) / elapsedSeconds),
                ReceivedSpeed = (float)((current.Received - previous.Received) / elapsedSeconds)
            };
        }
    }
}
