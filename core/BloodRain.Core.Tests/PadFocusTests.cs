using BloodRain.Core.Meta;
using Xunit;

namespace BloodRain.Core.Tests
{
    // 기획서 8장 '조작' 게임패드 '방향 + A' — 레벨업 밖 카드 고르기(절기·깨달음·검총)도 같은 규칙.
    public class PadFocusTests
    {
        [Fact]
        public void 처음엔_오른쪽이_맨_앞_왼쪽이_맨_끝()
        {
            Assert.Equal(0, PadFocus.Move(-1, 3, 1));
            Assert.Equal(2, PadFocus.Move(-1, 3, -1));
        }

        [Fact]
        public void 양_끝에서_돌아간다()
        {
            Assert.Equal(0, PadFocus.Move(2, 3, 1));
            Assert.Equal(2, PadFocus.Move(0, 3, -1));
            Assert.Equal(1, PadFocus.Move(0, 3, 1));
        }

        [Fact]
        public void 카드가_없으면_포커스도_없다()
        {
            Assert.Equal(-1, PadFocus.Move(-1, 0, 1));
            Assert.Equal(-1, PadFocus.Confirm(0, 0, out var f));
            Assert.Equal(-1, f);
        }

        [Fact]
        public void 포커스_없이_확인하면_첫_카드만_가리키고_고르지_않는다()
        {
            Assert.Equal(-1, PadFocus.Confirm(-1, 4, out var f));
            Assert.Equal(0, f);
            Assert.Equal(0, PadFocus.Confirm(f, 4, out f));
            Assert.Equal(2, PadFocus.Confirm(2, 4, out f));
            Assert.Equal(2, f);
        }
    }
}
