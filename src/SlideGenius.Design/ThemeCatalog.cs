using SlideGenius.Core.Model;

namespace SlideGenius.Design;

/// <summary>Hazır tema paletleri.</summary>
public static class ThemeCatalog
{
    public static Theme T(string id, string name, string bg, string text, string bg2, string text2, string[] acc, string head, string body, bool bold = true, Fill? back = null)
        => new() { Id = id, Name = name, Bg = bg, Text = text, Bg2 = bg2, Text2 = text2, Accents = acc, Link = acc[0], HeadingFont = head, BodyFont = body, TitleBold = bold, Background = back ?? Fill.Solid("bg") };
    public static readonly Theme[] All =
    [
        T("safir", "Safir", "#FFFFFF", "#141B2D", "#F1F4FA", "#5A6478", ["#2F5BEA", "#00A39A", "#F5A524", "#E5446D", "#7A5AF8", "#2AA7DE"], "Poppins", "Inter"),
        T("gece", "Gece Mavisi", "#0D1321", "#F4F6FB", "#19223A", "#A3AEC6", ["#5B8CFF", "#2ED9C3", "#FFC857", "#FF6B8B", "#A78BFA", "#5FD0F5"], "Sora", "Inter"),
        T("adacayi", "Adaçayı", "#F6F5EF", "#23312A", "#E7EADF", "#5F6F65", ["#3F6F55", "#C98A4B", "#8FAE7E", "#B4533C", "#5C7F92", "#D9B75C"], "Fraunces", "DM Sans"),
        T("mercan", "Mercan", "#FFF8F4", "#2B1D24", "#FFE8DD", "#7B6069", ["#F2545B", "#19647E", "#FFB45C", "#28AFB0", "#8E5AA8", "#5C80BC"], "Outfit", "DM Sans"),
        T("grafit", "Grafit", "#17181C", "#F3F3F1", "#25272E", "#A9ACB5", ["#F2C14E", "#4FB0C6", "#F78154", "#7BC47F", "#B08BE0", "#E5E7EB"], "Archivo", "Archivo"),
        T("lavanta", "Lavanta", "#FBFAFF", "#231D3B", "#EDE9FB", "#6A6386", ["#6C4CE0", "#E06CB4", "#3FB6C9", "#F2A65A", "#5D86F0", "#6CC08B"], "Plus Jakarta Sans", "Plus Jakarta Sans"),
        T("bordo", "Bordo Klasik", "#FFFDF9", "#2A1719", "#F3EADF", "#6E5A55", ["#7B1E32", "#B98B3E", "#2F4B5C", "#6B7F4F", "#A4583A", "#8C7B75"], "Playfair Display", "Lora"),
        T("orman", "Orman", "#10201A", "#F1F6EE", "#1C332A", "#A9BFB2", ["#A6CE5A", "#F0B95B", "#4FB89A", "#E8795A", "#7FC8E0", "#D8E3A2"], "Manrope", "Manrope"),
        T("mono", "Siyah Beyaz", "#FFFFFF", "#0A0A0A", "#F2F2F2", "#6B6B6B", ["#0A0A0A", "#FF4B1F", "#8A8A8A", "#3C3C3C", "#C4C4C4", "#5E5E5E"], "Space Grotesk", "Inter"),
        T("okyanus", "Okyanus", "#F3FAFB", "#0B2B36", "#DDF0F2", "#4E6E78", ["#0B7285", "#F08C46", "#22B8A6", "#E15554", "#4D6FD8", "#F2C94C"], "Manrope", "DM Sans"),
        T("altin", "Altın", "#14110C", "#F8F1E0", "#241E15", "#B9AC93", ["#D9A441", "#E8D5A3", "#A9764A", "#7FA99B", "#C96F5B", "#8C93B5"], "DM Serif Display", "DM Sans", false),
        T("sanayi", "Sanayi", "#EFEDE8", "#1E2225", "#DEDAD1", "#5D6266", ["#E8590C", "#1D4E68", "#F2B705", "#3E7C59", "#8D3B3B", "#7E8B91"], "Oswald", "Archivo"),
        T("seker", "Şeker", "#FFF6FB", "#3A1A3E", "#FFE3F1", "#7F5C84", ["#E0439A", "#6A5AF9", "#FF9A3D", "#17BEBB", "#F15BB5", "#FEC84B"], "Outfit", "Outfit"),
        T("neon", "Neon", "#0A0A12", "#F5F5FF", "#171728", "#A5A5C0", ["#B4FF39", "#7C5CFF", "#00E0FF", "#FF3D9A", "#FFD23F", "#FF7849"], "Space Grotesk", "Space Grotesk"),
        T("kahve", "Kahve", "#FAF5EF", "#33231A", "#EFE3D5", "#7A6556", ["#8C5A3C", "#D9914E", "#5B7553", "#B5483A", "#3F5E6B", "#CDAA7D"], "Roboto Slab", "DM Sans"),
        T("akademi", "Akademi", "#FFFFFF", "#1A2238", "#EEF1F6", "#586077", ["#1F3A68", "#B8860B", "#4A7C74", "#A23E48", "#6B5B95", "#7C8DA6"], "Lora", "Inter"),
    ];
    public static Theme Get(string id) => All.First(t => t.Id == id).Clone();
    /// <summary>Temayı sunuma uygular; içerik ve kullanıcının sabit renkleri korunur.</summary>
    public static void Apply(Presentation p, Theme t, bool resetBackgrounds)
    {
        p.Theme = t.Clone(); if (resetBackgrounds) foreach (var s in p.Slides) s.Background = null;
    }
}
