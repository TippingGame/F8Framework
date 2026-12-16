using F8Framework.Core;

namespace F8Framework.Tests
{
    public class SingletonProbe : SingletonMono<SingletonProbe>
    {
        public int Starts, Stops;
        protected override void Init() => Starts++;
        public override void OnQuitGame() => Stops++;
    }
}
