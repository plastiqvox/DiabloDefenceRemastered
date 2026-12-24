using DiabloDefenceRemastered.Core.Assets;

namespace DiabloDefenceRemastered.Tests.Assets;

/// <summary>압축된 채로 그래픽 카드에 올리는 그림 파일(<c>.bc3</c>).</summary>
public sealed class BlockImageTests
{
    private static byte[] Blocks(int width, int height)
    {
        var blocks = new byte[width * height];
        for (int i = 0; i < blocks.Length; i++) blocks[i] = (byte)(i * 7 + i / BlockImage.BlockBytes * 13);
        return blocks;
    }

    [Theory]
    [InlineData(4, 4)]
    [InlineData(64, 12)]
    [InlineData(20, 256)]
    public void Packed_blocks_come_back_unchanged(int width, int height)
    {
        var blocks = Blocks(width, height);
        var (back, w, h) = BlockImage.Unpack(BlockImage.Pack(blocks, width, height));
        Assert.Equal((width, height), (w, h));
        Assert.Equal(blocks, back);
    }

    [Fact]
    public void Sizes_that_do_not_fit_the_blocks_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => BlockImage.Pack(new byte[6 * 4], 6, 4));
        Assert.Throws<ArgumentException>(() => BlockImage.Pack(new byte[16], 8, 4));
    }

    [Fact]
    public void Broken_files_are_reported_instead_of_drawn()
    {
        var file = BlockImage.Pack(Blocks(64, 64), 64, 64);
        Assert.Throws<InvalidDataException>(() => BlockImage.Unpack([0x89, 0x50, 0x4E, 0x47, 0, 0, 0, 0, 0, 0, 0, 0, 0]));   // PNG
        Assert.ThrowsAny<IOException>(() => BlockImage.Unpack(file[..(file.Length / 2)]));
        Assert.Throws<InvalidDataException>(() => BlockImage.Unpack(file[..8]));
    }

    [Fact]
    public void Pages_keep_the_extension_and_share_one_meta()
    {
        Assert.True(BlockImage.Matches("own/bosses/a.bc3"));
        Assert.False(BlockImage.Matches("own/bosses/a.png"));
        Assert.Equal("own/bosses/a.bc3", SpriteMeta.PageFile("own/bosses/a.bc3", 0));
        Assert.Equal("own/bosses/a_p3.bc3", SpriteMeta.PageFile("own/bosses/a.bc3", 2));
        Assert.Equal("own/bosses/a.json", SpriteMeta.MetaFile("own/bosses/a.bc3"));
    }
}
