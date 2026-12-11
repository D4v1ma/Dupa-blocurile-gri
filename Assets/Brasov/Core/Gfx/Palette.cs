namespace Brasov.Gfx
{
    /// <summary>
    /// Colour palettes shared by the meshers (which pick variant indices) and the runtime material library
    /// (which turns indices into colours). Colours are sRGB.
    /// </summary>
    public static class Palette
    {
        /// <summary>Old town plaster: the pastel ochres, yellows, pinks and greens of Piața Sfatului.</summary>
        public static readonly ColorF[] OldTown =
        {
            ColorF.FromHex("E8C987"), ColorF.FromHex("F0DDB0"), ColorF.FromHex("E9B79A"), ColorF.FromHex("D9C9A3"),
            ColorF.FromHex("C9D3B2"), ColorF.FromHex("F2E6C8"), ColorF.FromHex("E3A77E"), ColorF.FromHex("D8E0E2"),
            ColorF.FromHex("EFD3C2"), ColorF.FromHex("CFB58C"), ColorF.FromHex("F4F0E6"), ColorF.FromHex("B8C4A0"),
            ColorF.FromHex("E6CFA0"), ColorF.FromHex("D7A88C"), ColorF.FromHex("C6D6CF"), ColorF.FromHex("EADBB8"),
        };

        /// <summary>
        /// Apartment blocks: index 0..2 = bare grey prefab concrete (never renovated), the rest are the colourful
        /// thermal-insulation renovations seen all over Tractorul, Răcădău and Astra.
        /// </summary>
        public static readonly ColorF[] Blocks =
        {
            ColorF.FromHex("FFFFFF"), ColorF.FromHex("E9E6DF"), ColorF.FromHex("D6D2CA"),
            ColorF.FromHex("EBD9A8"), ColorF.FromHex("E8B98C"), ColorF.FromHex("D8C7A8"), ColorF.FromHex("BFD1DC"),
            ColorF.FromHex("E6CDB8"), ColorF.FromHex("CFD8B8"), ColorF.FromHex("F0E2C0"), ColorF.FromHex("E0A882"),
            ColorF.FromHex("C9C2D6"), ColorF.FromHex("F2EEE3"), ColorF.FromHex("D9B88F"), ColorF.FromHex("B9C9B0"), ColorF.FromHex("E4D3C1"),
        };

        public static bool IsBarePanel(int tint) => tint <= 2;

        /// <summary>New developments: white, light grey, anthracite, warm accents.</summary>
        public static readonly ColorF[] Modern =
        {
            ColorF.FromHex("F5F4F0"), ColorF.FromHex("E2E2DE"), ColorF.FromHex("4A4E54"), ColorF.FromHex("C9BBA6"),
            ColorF.FromHex("D8D6D0"), ColorF.FromHex("8E949A"), ColorF.FromHex("F0EBE0"), ColorF.FromHex("B39572"),
        };

        public static readonly ColorF[] Villa =
        {
            ColorF.FromHex("F3EEE4"), ColorF.FromHex("EBD8B5"), ColorF.FromHex("E5C3A6"), ColorF.FromHex("D5DCC4"),
            ColorF.FromHex("F2E4CC"), ColorF.FromHex("DCCFBF"), ColorF.FromHex("E9E1D3"), ColorF.FromHex("CDB79C"),
        };

        public static readonly ColorF[] Roof =
        {
            ColorF.FromHex("FFFFFF"), ColorF.FromHex("E0C8B8"), ColorF.FromHex("C9B0A0"), ColorF.FromHex("8F8A86"),
            ColorF.FromHex("7A4A3A"), ColorF.FromHex("5C6670"), ColorF.FromHex("A4A9AE"), ColorF.FromHex("6E3B2E"),
        };

        /// <summary>Car paint colours, weighted towards the greys, whites and blacks of Romanian traffic.</summary>
        public static readonly ColorF[] Cars =
        {
            ColorF.FromHex("E8E8E6"), ColorF.FromHex("B9BCC0"), ColorF.FromHex("6F7378"), ColorF.FromHex("1E2023"),
            ColorF.FromHex("7E1A1A"), ColorF.FromHex("1D3A6B"), ColorF.FromHex("2F4A35"), ColorF.FromHex("C9B48F"),
            ColorF.FromHex("A3A6AA"), ColorF.FromHex("F2F2F2"), ColorF.FromHex("3B3F45"), ColorF.FromHex("8C5A2B"),
            ColorF.FromHex("D4D2C8"), ColorF.FromHex("0F2342"), ColorF.FromHex("4F5B66"), ColorF.FromHex("B22B22"),
        };

        public static readonly ColorF TaxiYellow = ColorF.FromHex("F2C300");
        public static readonly ColorF PoliceBlue = ColorF.FromHex("1C3F8C");
        public static readonly ColorF BusRed = ColorF.FromHex("C8102E");

        public static readonly ColorF[] Garage =
        {
            ColorF.FromHex("5E7A55"), ColorF.FromHex("7C5B3E"), ColorF.FromHex("8A8F93"), ColorF.FromHex("3D5A80"),
            ColorF.FromHex("9C3D2E"), ColorF.FromHex("B5A47E"), ColorF.FromHex("6B6B6B"), ColorF.FromHex("4E6E6E"),
        };

        public static readonly ColorF[] Awning =
        {
            ColorF.FromHex("8E1B1B"), ColorF.FromHex("1F4D3A"), ColorF.FromHex("2C3E66"), ColorF.FromHex("C47A1E"),
            ColorF.FromHex("5A2E4A"), ColorF.FromHex("3C3C3C"), ColorF.FromHex("B23A2E"), ColorF.FromHex("2F6B5E"),
        };

        public static readonly ColorF[] Skin =
        {
            ColorF.FromHex("F2D3BE"), ColorF.FromHex("E8C0A0"), ColorF.FromHex("D9A782"), ColorF.FromHex("C68E66"),
            ColorF.FromHex("A86F4C"), ColorF.FromHex("7E4F33"),
        };

        public static readonly ColorF[] Hair =
        {
            ColorF.FromHex("1B1612"), ColorF.FromHex("3A2A1E"), ColorF.FromHex("5C4030"), ColorF.FromHex("8A6440"),
            ColorF.FromHex("C9A26A"), ColorF.FromHex("9C9A96"), ColorF.FromHex("E2DED8"), ColorF.FromHex("7A2E1E"),
        };

        public static readonly ColorF[] Clothes =
        {
            ColorF.FromHex("1F2328"), ColorF.FromHex("3A4250"), ColorF.FromHex("5B6B7A"), ColorF.FromHex("8B95A0"),
            ColorF.FromHex("E8E6E0"), ColorF.FromHex("7A2B2B"), ColorF.FromHex("2E4A3A"), ColorF.FromHex("6B5A44"),
            ColorF.FromHex("2B3A5A"), ColorF.FromHex("B98C5A"), ColorF.FromHex("4A3A5A"), ColorF.FromHex("C8B89A"),
            ColorF.FromHex("A33A2A"), ColorF.FromHex("2F5F7F"), ColorF.FromHex("D9C44A"), ColorF.FromHex("111111"),
        };

        public static ColorF Pick(ColorF[] palette, int index) => palette[((index % palette.Length) + palette.Length) % palette.Length];

        // Variant ranges for plaster-like wall materials (MatSlot.Plaster and the far-LOD facades).
        public const int OldTownBase = 0, BlocksBase = 16, VillaBase = 32, ModernBase = 40;

        /// <summary>Wall colour for a plaster/facade variant.</summary>
        public static ColorF Wall(int variant)
        {
            if (variant < BlocksBase) return Pick(OldTown, variant - OldTownBase);
            if (variant < VillaBase) return Pick(Blocks, variant - BlocksBase);
            if (variant < ModernBase) return Pick(Villa, variant - VillaBase);
            return Pick(Modern, variant - ModernBase);
        }

        public const int CarTaxi = 16, CarPolice = 17, CarBus = 18, CarAmbulance = 19, CarFire = 20, CarGarbage = 21, CarCourier = 22;

        public static ColorF Car(int variant)
        {
            switch (variant)
            {
                case CarTaxi: return TaxiYellow;
                case CarPolice: return PoliceBlue;
                case CarBus: return BusRed;
                case CarAmbulance: return ColorF.FromHex("F4F1E8");
                case CarFire: return ColorF.FromHex("B3121B");
                case CarGarbage: return ColorF.FromHex("E07A1F");
                case CarCourier: return ColorF.FromHex("D62F2F");
                default: return Pick(Cars, variant);
            }
        }

        /// <summary>The tint the runtime applies to a material id (multiplied with the texture).</summary>
        public static ColorF ColorFor(MatSlot slot, int variant)
        {
            switch (slot)
            {
                case MatSlot.Plaster:
                case MatSlot.FacadeOld:
                case MatSlot.FacadeBaroque:
                case MatSlot.FacadeVilla:
                case MatSlot.FacadeModern:
                case MatSlot.FacadeHotel:
                case MatSlot.FacadePanel:
                    return Wall(variant);
                case MatSlot.PanelConcrete:
                    return Pick(Blocks, variant);
                case MatSlot.ModernFacade:
                    return Pick(Modern, variant);
                case MatSlot.RoofTiles:
                case MatSlot.RoofMetal:
                    return Pick(Roof, variant);
                case MatSlot.Door:
                case MatSlot.Shutter:
                    return Pick(Garage, variant);
                case MatSlot.Awning:
                    return Pick(Awning, variant);
                case MatSlot.CarPaint:
                    return Car(variant);
                case MatSlot.PaintedWood:
                    return Pick(Garage, variant);
                case MatSlot.Frame:
                    return variant == 0 ? ColorF.FromHex("F4F4F2") : variant == 1 ? ColorF.FromHex("5A3E2B") : variant == 2 ? ColorF.FromHex("3A3D42") : ColorF.FromHex("C9C4BA");
                default:
                    return ColorF.White;
            }
        }
    }
}
