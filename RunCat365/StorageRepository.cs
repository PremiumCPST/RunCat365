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

namespace RunCat365
{
    enum Drive
    {
        C,
        D
    }

    internal static class DriveExtension
    {
        internal static string GetString(this Drive drive)
        {
            return drive switch
            {
                Drive.C => "C Drive",
                Drive.D => "D Drive",
                _ => "",
            };
        }

        internal static string GetLocalizedString(this Drive drive)
        {
            return drive switch
            {
                Drive.C => Strings.SystemInfo_DriveC,
                Drive.D => Strings.SystemInfo_DriveD,
                _ => "",
            };
        }

        internal static Drive? CreateFromString(string? value)
        {
            return value switch
            {
                "C:\\" => Drive.C,
                "D:\\" => Drive.D,
                _ => null,
            };
        }
    }

    struct StorageInfo
    {
        internal Drive Drive { get; set; }
        internal long TotalSize { get; set; }
        internal long AvailableSpaceSize { get; set; }
        internal long UsedSpaceSize { get; set; }
    }

    internal static class StorageInfoExtension
    {
        internal static List<string> GenerateIndicator(this List<StorageInfo> storageInfoList)
        {
            var resultLines = new List<string>
            {
                TreeFormatter.CreateRoot($"{Strings.SystemInfo_Storage}:")
            };

            if (storageInfoList.Count == 0) return resultLines;

            for (int i = 0; i < storageInfoList.Count; i++)
            {
                var info = storageInfoList[i];
                var isLastItem = (i == storageInfoList.Count - 1);
                var percentage = ((double)info.UsedSpaceSize / info.TotalSize) * 100.0;
                resultLines.Add(TreeFormatter.CreateNode($"{info.Drive.GetLocalizedString()}: {percentage:f1}%", isLastItem));
                resultLines.Add(TreeFormatter.CreateNestedNode($"{Strings.SystemInfo_Used}: {info.UsedSpaceSize.ToByteFormatted()}", isLastItem, false));
                resultLines.Add(TreeFormatter.CreateNestedNode($"{Strings.SystemInfo_Available}: {info.AvailableSpaceSize.ToByteFormatted()}", isLastItem, true));
            }

            return resultLines;
        }
    }

    internal class StorageRepository
    {
        internal List<StorageInfo> Sample()
        {
            var readings = new List<StorageInfo>();
            foreach (var driveInfo in DriveInfo.GetDrives())
            {
                if (DriveExtension.CreateFromString(driveInfo.Name) is not Drive drive) continue;
                try
                {
                    if (!driveInfo.IsReady) continue;
                    var total = driveInfo.TotalSize;
                    var available = driveInfo.AvailableFreeSpace;
                    if (total <= 0 || available < 0 || available > total) continue;
                    readings.Add(new StorageInfo
                    {
                        Drive = drive,
                        TotalSize = total,
                        AvailableSpaceSize = available,
                        UsedSpaceSize = total - available
                    });
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Debug.WriteLine($"{driveInfo.Name} sample failed: {exception.Message}");
                }
            }
            return readings;
        }
    }
}
