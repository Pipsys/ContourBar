using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace ContourBar
{
    internal sealed class TaskbarAutomation : IDisposable
    {
        private const int BoundingRectangle = 30001, AutomationId = 30011, ClassName = 30012, IsOffscreen = 30022;
        private const int Descendants = 4, CachedPropertiesOnly = 0;
        private IUIAutomation automation;
        private IUIAutomationCacheRequest cache;
        private IntPtr rawView;

        internal struct Control
        {
            internal string Id, Class;
            internal double[] Bounds;
        }

        internal IEnumerable<Control> Read(IntPtr taskbar)
        {
            if (automation == null)
                Initialize();

            IUIAutomationElement root = automation.ElementFromHandle(taskbar);
            if (root == null)
                yield break;
            IUIAutomationElementArray items = null;
            try
            {
                items = root.FindAllBuildCache(Descendants, rawView, cache);
                if (items == null)
                    yield break;
                int count = items.GetLength();
                for (int i = 0; i < count; i++)
                {
                    IUIAutomationElement item = items.GetElement(i);
                    if (item == null)
                        continue;
                    Control control;
                    try
                    {
                        string id = item.GetCachedPropertyValue(AutomationId) as string ?? string.Empty;
                        if (true.Equals(item.GetCachedPropertyValue(IsOffscreen)))
                        {
                            if (id != "TaskbarFrame")
                                continue;
                            control = new Control { Id = id, Class = string.Empty };
                        }
                        else
                        {
                            control = new Control
                            {
                                Id = id,
                                Class = item.GetCachedPropertyValue(ClassName) as string ?? string.Empty,
                                Bounds = item.GetCachedPropertyValue(BoundingRectangle) as double[]
                            };
                        }
                    }
                    finally { Marshal.ReleaseComObject(item); }
                    yield return control;
                }
            }
            finally
            {
                if (items != null)
                    Marshal.ReleaseComObject(items);
                Marshal.ReleaseComObject(root);
            }
        }

        private void Initialize()
        {
            automation = (IUIAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("ff48dba4-60ef-4201-aa87-54103eef594e")));
            try
            {
                rawView = automation.GetRawViewCondition();
                cache = automation.CreateCacheRequest();
                cache.SetTreeFilter(rawView);
                cache.SetAutomationElementMode(CachedPropertiesOnly);
                cache.AddProperty(AutomationId);
                cache.AddProperty(ClassName);
                cache.AddProperty(IsOffscreen);
                cache.AddProperty(BoundingRectangle);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (cache != null)
            {
                Marshal.ReleaseComObject(cache);
                cache = null;
            }
            if (rawView != IntPtr.Zero)
            {
                Marshal.Release(rawView);
                rawView = IntPtr.Zero;
            }
            if (automation != null)
            {
                Marshal.ReleaseComObject(automation);
                automation = null;
            }
        }

        // These declarations follow the UIAutomationClient.h vtable order through the last member used.
        [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomation
        {
            bool CompareElements(IUIAutomationElement first, IUIAutomationElement second);
            bool CompareRuntimeIds(IntPtr first, IntPtr second);
            IUIAutomationElement GetRootElement();
            IUIAutomationElement ElementFromHandle(IntPtr window);
            IUIAutomationElement ElementFromPoint(Point point);
            IUIAutomationElement GetFocusedElement();
            IUIAutomationElement GetRootElementBuildCache(IUIAutomationCacheRequest request);
            IUIAutomationElement ElementFromHandleBuildCache(IntPtr window, IUIAutomationCacheRequest request);
            IUIAutomationElement ElementFromPointBuildCache(Point point, IUIAutomationCacheRequest request);
            IUIAutomationElement GetFocusedElementBuildCache(IUIAutomationCacheRequest request);
            IntPtr CreateTreeWalker(IntPtr condition);
            IntPtr GetControlViewWalker();
            IntPtr GetContentViewWalker();
            IntPtr GetRawViewWalker();
            IntPtr GetRawViewCondition();
            IntPtr GetControlViewCondition();
            IntPtr GetContentViewCondition();
            IUIAutomationCacheRequest CreateCacheRequest();
        }

        [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationElement
        {
            void SetFocus();
            IntPtr GetRuntimeId();
            IUIAutomationElement FindFirst(int scope, IntPtr condition);
            IUIAutomationElementArray FindAll(int scope, IntPtr condition);
            IUIAutomationElement FindFirstBuildCache(int scope, IntPtr condition, IUIAutomationCacheRequest request);
            IUIAutomationElementArray FindAllBuildCache(int scope, IntPtr condition, IUIAutomationCacheRequest request);
            IUIAutomationElement BuildUpdatedCache(IUIAutomationCacheRequest request);
            [return: MarshalAs(UnmanagedType.Struct)] object GetCurrentPropertyValue(int property);
            [return: MarshalAs(UnmanagedType.Struct)] object GetCurrentPropertyValueEx(int property, bool ignoreDefault);
            [return: MarshalAs(UnmanagedType.Struct)] object GetCachedPropertyValue(int property);
        }

        [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationElementArray
        {
            int GetLength();
            IUIAutomationElement GetElement(int index);
        }

        [ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationCacheRequest
        {
            void AddProperty(int property);
            void AddPattern(int pattern);
            IUIAutomationCacheRequest Clone();
            int GetTreeScope();
            void SetTreeScope(int scope);
            IntPtr GetTreeFilter();
            void SetTreeFilter(IntPtr condition);
            int GetAutomationElementMode();
            void SetAutomationElementMode(int mode);
        }
    }
}
