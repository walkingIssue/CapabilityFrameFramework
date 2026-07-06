using CapabilityFrame.Framework.Core.Debugging;

namespace Coding.Agent.Workflow.Debug.Hooks;

public sealed class CodingAgentWorkflowDebugJsonDumpHook : DebugJsonDumpRuntimeHook
{
    public CodingAgentWorkflowDebugJsonDumpHook()
        : base("coding.agent.workflow.debug_json_dump")
    {
    }
}
