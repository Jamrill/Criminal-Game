using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace JuegoCriminal.Construction
{
    // One cooperative budget shared by every plot and wall, not 2 ms per object.
    // Unity object access stays on the main thread. Iterators own all intermediate
    // data and must yield inside expensive loops, not just between entire rooms.
    public static class ConstructionWork
    {
        public const double FrameMilliseconds=2;
        static int frame=-1;
        static double spent;
        public static double LastSliceMilliseconds {get;private set;}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){frame=-1;spent=0;LastSliceMilliseconds=0;}

        public static bool AdvanceFrame(IEnumerator<int> work)
        {
            if(frame!=Time.frameCount){frame=Time.frameCount;spent=0;}
            if(spent>=FrameMilliseconds)return false;
            // Do not let the wall pass consume the whole allowance every frame
            // while room completion is adding tiles and invalidating that pass.
            bool done=Advance(work,System.Math.Min(.75,FrameMilliseconds-spent));
            spent+=LastSliceMilliseconds;return done;
        }
        // Also used by editor regression tests to simulate individual slices.
        public static bool Advance(IEnumerator<int> work,double milliseconds)
        {
            var clock=Stopwatch.StartNew();bool done=false;
            do {if(!work.MoveNext()){done=true;break;}}
            while(clock.Elapsed.TotalMilliseconds<milliseconds);
            LastSliceMilliseconds=clock.Elapsed.TotalMilliseconds;return done;
        }
    }
}
