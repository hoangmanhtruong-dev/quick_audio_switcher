using System;
using System.Runtime.InteropServices;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class PolicyConfigTests : ITestSuite
    {
        public string Name => "PolicyConfig";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_PolicyConfigClient_Instantiation", Test_PolicyConfigClient_Instantiation);
            registry.Add("Test_IPolicyConfig_QueryInterface", Test_IPolicyConfig_QueryInterface);
            registry.Add("Test_PolicyConfig_SetDefaultEndpoint_SafeInvocation", Test_PolicyConfig_SetDefaultEndpoint_SafeInvocation);
        }

        private void Test_PolicyConfigClient_Instantiation()
        {
            var client = new PolicyConfigClient();
            Assert.NotNull(client, "PolicyConfigClient COM object should be successfully instantiated");
            Marshal.ReleaseComObject(client);
        }

        private void Test_IPolicyConfig_QueryInterface()
        {
            var client = new PolicyConfigClient();
            Assert.IsTrue(client is IPolicyConfig, "PolicyConfigClient should support IPolicyConfig interface");
            Marshal.ReleaseComObject(client);
        }

        private void Test_PolicyConfig_SetDefaultEndpoint_SafeInvocation()
        {
            var client = new PolicyConfigClient();
            try
            {
                var policy = (IPolicyConfig)client;
                // Non-existent dummy device GUID with [PreserveSig] should return HRESULT error (not crash)
                int hr = policy.SetDefaultEndpoint("{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}", ERole.eMultimedia);
                Assert.IsTrue(hr != 0, $"Setting non-existent endpoint returned unexpected hr: {hr}");
            }
            finally
            {
                Marshal.ReleaseComObject(client);
            }
        }
    }
}
