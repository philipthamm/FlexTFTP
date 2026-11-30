namespace FlexTFTP;

public enum ProgressBarDisplayText
{
    Percentage,
    CustomText
}

internal sealed class ProgressBarWithCaption : ProgressBar
{
    private const int WmPaint = 0x000F;
    private string _customText = "";

    public ProgressBarDisplayText DisplayStyle { get; set; }

    public string CustomText
    {
        get => _customText;
        set
        {
            _customText = value;
            Invalidate();
        }
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg != WmPaint)
            return;

        string caption = DisplayStyle == ProgressBarDisplayText.CustomText
            ? CustomText
            : $"{Convert.ToInt32(Value / (double)Maximum * 100)}%";
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.WordEllipsis;

        using var graphics = Graphics.FromHwnd(Handle);
        using var font = new Font("Arial", 8.25F, FontStyle.Regular);
        TextRenderer.DrawText(graphics, caption, font, new Rectangle(0, 0, Width, Height), Color.Black, flags);
    }
}
