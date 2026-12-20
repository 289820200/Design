using Luban.CodeTarget;
using Luban.CSharp.CodeTarget;
using Scriban;

namespace Luban.GameFramework
{
    /// <summary>
    /// gf-cs-bin 代码目标。生成 C# 9 配置表，并在生成前做方案门禁。
    /// </summary>
    [CodeTarget("gf-cs-bin")]
    public sealed class GfCsharpBinCodeTarget : CsharpBinCodeTarget
    {
        public override void ValidateDefinition(GenerationContext ctx)
        {
            base.ValidateDefinition(ctx);
            GfSchema.ValidateSchema(ctx.ExportTables);
        }

        protected override void OnCreateTemplateContext(TemplateContext ctx)
        {
            base.OnCreateTemplateContext(ctx);
            ctx.PushGlobal(new GfCsharpBinTemplateExtension());
        }
    }
}
