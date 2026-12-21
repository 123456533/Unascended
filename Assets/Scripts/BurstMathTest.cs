using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

// Tiny smoke test: a Burst-compiled job doing Unity.Mathematics work.
// Attach to any GameObject and press Play; the result is logged once.
public class BurstMathTest : MonoBehaviour
{
    [BurstCompile]
    struct RotateJob : IJob
    {
        public float3 Input;
        public NativeArray<float3> Output;

        public void Execute()
        {
            quaternion q = quaternion.RotateY(math.radians(90f));
            Output[0] = math.mul(q, Input) * 2f;
        }
    }

    void Start()
    {
        var output = new NativeArray<float3>(1, Allocator.TempJob);
        new RotateJob { Input = new float3(1f, 0f, 0f), Output = output }.Run();
        // Expected roughly (0, 0, -2)
        Debug.Log($"[BurstMathTest] Result: {output[0]}  (Burst enabled: {BurstCompiler.IsEnabled})");
        output.Dispose();
    }
}
