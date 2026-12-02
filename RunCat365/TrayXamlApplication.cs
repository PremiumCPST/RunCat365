// Copyright 2020 Takuto Nakamura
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

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.XamlTypeInfo;
using System.Runtime.InteropServices;
using FormsApplication = System.Windows.Forms.Application;
using XamlApplication = Microsoft.UI.Xaml.Application;

namespace RunCat365
{
    internal sealed class TrayXamlApplication : XamlApplication, IXamlMetadataProvider, IDisposable
    {
        private readonly XamlControlsXamlMetaDataProvider metadata;
        private readonly WindowsXamlManager manager;

        private TrayXamlApplication()
        {
            metadata = new XamlControlsXamlMetaDataProvider();
            manager = WindowsXamlManager.InitializeForCurrentThread();
        }

        internal static void Run(Action runTray)
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            var queue = DispatcherQueueController.CreateOnCurrentThread();
            try
            {
                using var app = new TrayXamlApplication();
                var filter = new ContentMessageFilter();
                FormsApplication.AddMessageFilter(filter);
                try
                {
                    runTray();
                }
                finally
                {
                    FormsApplication.RemoveMessageFilter(filter);
                }
            }
            finally
            {
                queue.ShutdownQueue();
            }
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            Resources.MergedDictionaries.Add(new XamlControlsResources());
        }

        IXamlType IXamlMetadataProvider.GetXamlType(Type type) => metadata.GetXamlType(type);

        IXamlType IXamlMetadataProvider.GetXamlType(string fullName) => metadata.GetXamlType(fullName);

        XmlnsDefinition[] IXamlMetadataProvider.GetXmlnsDefinitions() => metadata.GetXmlnsDefinitions();

        public void Dispose() => manager.Dispose();

        private sealed class ContentMessageFilter : IMessageFilter
        {
            public bool PreFilterMessage(ref Message message)
            {
                var nativeMessage = new NativeMessage
                {
                    Window = message.HWnd,
                    Message = (uint)message.Msg,
                    WParam = message.WParam,
                    LParam = message.LParam,
                };
                return ContentPreTranslateMessage(ref nativeMessage);
            }

            [DllImport("Microsoft.UI.Windowing.Core.dll", ExactSpelling = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool ContentPreTranslateMessage(ref NativeMessage message);

            [StructLayout(LayoutKind.Sequential)]
            private struct NativeMessage
            {
                public IntPtr Window;
                public uint Message;
                public IntPtr WParam;
                public IntPtr LParam;
                public uint Time;
                public int X;
                public int Y;
                public uint Private;
            }
        }
    }
}
