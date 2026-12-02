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

namespace RunCat365
{
    internal static class GlobalLoad
    {
        private const double GiB = 1_073_741_824;

        internal static float Target(float? cpu, float? gpu, long total, long? available)
        {
            var memory = 0.0;
            if (total > 0 && available is long bytes && bytes >= 0 && bytes <= total)
            {
                var reserve = Math.Clamp(total / 8.0, 0.5 * GiB, 2 * GiB);
                memory = 40 * Math.Clamp((reserve - bytes) / (0.75 * reserve), 0, 1);
            }
            return (float)Math.Max(Math.Max(Activity(cpu), Activity(gpu)), memory);
        }

        private static double Activity(float? percent) => percent is float value && float.IsFinite(value)
            ? 100 * Math.Clamp((value - 5) / 95.0, 0, 1)
            : 0;

        internal static float Advance(float previous, float target) => previous + (target - previous) / 4f;
    }
}
