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
using System.Runtime.InteropServices;
using FormsApplication = System.Windows.Forms.Application;
using XamlApplication = Microsoft.UI.Xaml.Application;

namespace RunCat365;

internal sealed class TrayXamlApplication : XamlApplication
{
    private static TrayXamlApplication? instance;
    internal static bool IsExiting { get; private set; }

    internal static void Run(Action runTray)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        XamlApplication.Start(_ =>
        {
            var app = new TrayXamlApplication();
            instance = app;
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(dispatcher));
            dispatcher.TryEnqueue(() =>
            {
                var inputFilter = new XamlInputFilter();
                FormsApplication.AddMessageFilter(inputFilter);
                try
                {
                    runTray();
                }
                finally
                {
                    FormsApplication.RemoveMessageFilter(inputFilter);
                    IsExiting = true;
                    app.Exit();
                    instance = null;
                }
            });
        });
    }

    internal static void RequestExit()
    {
        IsExiting = true;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // The Infos window is created on demand after a tray icon click.
    }

    // WinForms owns the tray message loop. Let WinUI process input before that loop dispatches it.
    private sealed class XamlInputFilter : IMessageFilter
    {
        public bool PreFilterMessage(ref Message message)
        {
            var native = new NativeMessage
            {
                Window = message.HWnd,
                Id = (uint)message.Msg,
                WParam = message.WParam,
                LParam = message.LParam,
            };
            return ContentPreTranslateMessage(ref native);
        }

        [DllImport("Microsoft.UI.Windowing.Core.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ContentPreTranslateMessage(ref NativeMessage message);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMessage
        {
            internal IntPtr Window;
            internal uint Id;
            internal IntPtr WParam;
            internal IntPtr LParam;
            internal uint Time;
            internal Point CursorPosition;
            internal uint Private;
        }
    }
}
