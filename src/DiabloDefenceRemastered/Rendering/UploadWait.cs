using System.Reflection;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// MonoGame 은 <c>Texture2D.SetData</c> 끝마다 <c>glFinish</c> 로 GPU 가 밀린 일을 다 마칠 때까지 기다린다. 놀다가 미니맵이나 처음 나온 글자 하나를 올려도
/// 그 장이 30~40ms 멈췄다(2027-01-02 측정). OpenGL 은 올리는 호출이 돌아올 때 이미 값을 가져간 뒤라 기다리지 않아도 그림은 같다.
/// 엔진에 끄는 설정이 없어 그 함수 자리에 빈 함수를 꽂는다. 엔진 판이 바뀌어 자리를 못 찾으면 원래대로 기다린다.
/// </summary>
internal static class UploadWait
{
    public static void Skip(IAppLog log)
    {
        try
        {
            var gl = typeof(GraphicsDevice).Assembly.GetType("MonoGame.OpenGL.GL");
            var finish = gl?.GetField("Finish", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (finish is null) { log.Info("UPLOAD wait=on reason=\"엔진에서 Finish 를 못 찾음\""); return; }
            finish.SetValue(null, Delegate.CreateDelegate(finish.FieldType, typeof(UploadWait).GetMethod(nameof(Nothing), BindingFlags.Static | BindingFlags.NonPublic)!));
            log.Info("UPLOAD wait=off");
        }
        catch (Exception e) { log.Info($"UPLOAD wait=on reason=\"{e.GetType().Name}: {e.Message}\""); }
    }

    private static void Nothing() { }
}
