using PropertyPro.Domain.Enums;

namespace PropertyPro.Infrastructure.Persistence.Seed;

/// <summary>Static demo catalogue (Ahmedabad / Gandhinagar). Kept separate from the seeding logic for readability.</summary>
internal static class SeedData
{
    public static string Img(string id, int w = 1200) => $"https://images.unsplash.com/photo-{id}?auto=format&fit=crop&w={w}&q=70";

    public static readonly (string Name, string City, double Lat, double Lng)[] Localities =
    [
        ("Bopal", "Ahmedabad", 23.0336, 72.4630),
        ("South Bopal", "Ahmedabad", 23.0172, 72.4702),
        ("Shela", "Ahmedabad", 23.0011, 72.4558),
        ("SG Highway", "Ahmedabad", 23.0352, 72.5071),
        ("Prahlad Nagar", "Ahmedabad", 23.0121, 72.5108),
        ("Satellite", "Ahmedabad", 23.0291, 72.5174),
        ("Thaltej", "Ahmedabad", 23.0500, 72.5003),
        ("Vastrapur", "Ahmedabad", 23.0370, 72.5290),
        ("Gota", "Ahmedabad", 23.1031, 72.5430),
        ("Chandkheda", "Ahmedabad", 23.1099, 72.5849),
        ("Science City", "Ahmedabad", 23.0780, 72.5020),
        ("Navrangpura", "Ahmedabad", 23.0365, 72.5611),
    ];

    public static readonly (string Name, string Icon, string Category)[] Amenities =
    [
        ("Parking", "car", "Convenience"), ("Lift", "lift", "Convenience"), ("Power Backup", "zap", "Convenience"),
        ("24x7 Security", "shield", "Safety"), ("CCTV", "camera", "Safety"), ("Fire Safety", "flame", "Safety"),
        ("Gym", "dumbbell", "Lifestyle"), ("Swimming Pool", "waves", "Lifestyle"), ("Club House", "home", "Lifestyle"),
        ("Children's Play Area", "smile", "Lifestyle"), ("Garden", "trees", "Lifestyle"), ("Jogging Track", "activity", "Lifestyle"),
        ("Multipurpose Hall", "users", "Lifestyle"), ("Rainwater Harvesting", "droplet", "Green"), ("Solar Panels", "sun", "Green"),
        ("Gas Pipeline", "flame", "Convenience"), ("Intercom", "phone", "Convenience"), ("Visitor Parking", "car", "Convenience"),
        ("Conference Room", "briefcase", "Commercial"), ("Cafeteria", "coffee", "Commercial"),
    ];

    public static readonly (string Name, NearbyCategory Category, double Lat, double Lng)[] Nearby =
    [
        ("Delhi Public School, Bopal", NearbyCategory.School, 23.0287, 72.4697),
        ("Shanti Asiatic School", NearbyCategory.School, 23.0381, 72.4801),
        ("Eklavya School", NearbyCategory.School, 23.0012, 72.4881),
        ("Udgam School for Children", NearbyCategory.School, 23.0521, 72.5062),
        ("Anand Niketan School, Satellite", NearbyCategory.School, 23.0282, 72.5251),
        ("Zydus School for Excellence", NearbyCategory.School, 23.0051, 72.5222),
        ("Calorx Public School", NearbyCategory.School, 23.0791, 72.5421),
        ("Kendriya Vidyalaya, Sabarmati", NearbyCategory.School, 23.0881, 72.5871),
        ("Zydus Hospital", NearbyCategory.Hospital, 23.0561, 72.5171),
        ("CIMS Hospital", NearbyCategory.Hospital, 23.0752, 72.5061),
        ("Shalby Hospital, SG Highway", NearbyCategory.Hospital, 23.0281, 72.5071),
        ("Sterling Hospital", NearbyCategory.Hospital, 23.0481, 72.5301),
        ("SAL Hospital", NearbyCategory.Hospital, 23.0511, 72.5331),
        ("Apollo Hospitals, Bhat", NearbyCategory.Hospital, 23.1271, 72.6291),
        ("Bopal Multispeciality Hospital", NearbyCategory.Hospital, 23.0302, 72.4651),
        ("Thaltej Metro Station", NearbyCategory.Metro, 23.0511, 72.5171),
        ("Doordarshan Kendra Metro", NearbyCategory.Metro, 23.0461, 72.5301),
        ("Gurukul Road Metro", NearbyCategory.Metro, 23.0451, 72.5391),
        ("Commerce Six Roads Metro", NearbyCategory.Metro, 23.0371, 72.5551),
        ("Motera Stadium Metro", NearbyCategory.Metro, 23.0921, 72.5961),
        ("AEC Metro Station", NearbyCategory.Metro, 23.0811, 72.5881),
        ("Ahmedabad One Mall", NearbyCategory.Mall, 23.0401, 72.5311),
        ("Palladium Mall", NearbyCategory.Mall, 23.0481, 72.5081),
        ("Iscon Mega Mall", NearbyCategory.Mall, 23.0271, 72.5071),
        ("TRP Mall, Bopal", NearbyCategory.Mall, 23.0331, 72.4701),
        ("Himalaya Mall", NearbyCategory.Mall, 23.0481, 72.5371),
        ("Shilp Arcade, Gota", NearbyCategory.Mall, 23.1011, 72.5451),
    ];

    public sealed record AgentSeed(string Name, string Designation, string Phone, string Email, int Experience, string Languages, string Specialization, string Bio, decimal Target);

    public static readonly AgentSeed[] Agents =
    [
        new("Amit Patel", "Senior Property Consultant", "+91 98765 43210", "amit.patel@propertypro.in", 9, "Gujarati, Hindi, English", "Apartments in Bopal, Shela & South Bopal",
            "Amit has helped 300+ families find homes in west Ahmedabad and is known for honest pricing advice.", 15_000_000),
        new("Nidhi Bhatt", "Property Consultant", "+91 98250 11223", "nidhi.bhatt@propertypro.in", 6, "Gujarati, Hindi, English", "Premium villas & penthouses",
            "Nidhi specialises in luxury villas along SG Highway and Thaltej with a strong network of developers.", 20_000_000),
        new("Hardik Joshi", "Commercial Leasing Manager", "+91 99099 44556", "hardik.joshi@propertypro.in", 11, "Gujarati, Hindi, English", "Offices, showrooms & retail",
            "Hardik manages commercial leasing for corporates across Prahlad Nagar, SG Highway and Science City.", 25_000_000),
        new("Ritu Trivedi", "Rental Specialist", "+91 97277 88990", "ritu.trivedi@propertypro.in", 5, "Gujarati, Hindi, English, Marathi", "Rentals for families & professionals",
            "Ritu handles rentals end-to-end — from shortlisting to agreement and move-in.", 3_000_000),
        new("Sandeep Rawal", "Property Consultant", "+91 94260 33445", "sandeep.rawal@propertypro.in", 7, "Gujarati, Hindi, Rajasthani", "North Ahmedabad: Gota, Chandkheda",
            "Sandeep covers new projects in Gota and Chandkheda and guides first-time buyers through home loans.", 12_000_000),
        new("Krupa Modi", "Land & Plots Advisor", "+91 98980 66778", "krupa.modi@propertypro.in", 8, "Gujarati, Hindi, English", "Residential plots & investment land",
            "Krupa advises investors on title-clear plots and land parcels around Shela and Gota.", 10_000_000),
    ];

    public sealed record PropertySeed(
        string Title, PropertyType Type, PropertyPurpose Purpose, decimal Price, int Area, int? Bhk, int? Bath, int? Floor, int? TotalFloors,
        int? Parking, FurnishingType? Furnishing, PossessionStatus Possession, int? YearBuilt, string Locality, string Address, int AgentIndex,
        PropertyStatus Status, bool Verified, bool Featured, bool Project, string? ProjectName, string Facing, string[] Images, string[] Amenities,
        string Description, int DaysAgo);

    private static readonly string[] AptA = ["1545324418-cc1a3fa10c00", "1502672260266-1c1ef2d93688", "1505691938895-1758d7feb511", "1484154218962-a197022b5858", "1552321554-5fefe8c9ef14"];
    private static readonly string[] AptB = ["1460317442991-0ec209397118", "1560448204-e02f11c3d0e2", "1522708323590-d24dbb6b0267", "1556909114-f6e7ad7d3136", "1505691938895-1758d7feb511"];
    private static readonly string[] AptC = ["1574362848149-11496d93a7c7", "1493809842364-78817add7ffb", "1600210492486-724fe5c67fb0", "1484154218962-a197022b5858"];
    private static readonly string[] AptD = ["1567496898669-ee935f5f647a", "1600607687939-ce8a6c25118c", "1522708323590-d24dbb6b0267", "1552321554-5fefe8c9ef14"];
    private static readonly string[] VillaA = ["1613490493576-7fde63acd811", "1600566753190-17f0baa2a6c3", "1600607687939-ce8a6c25118c", "1505691938895-1758d7feb511", "1556909114-f6e7ad7d3136"];
    private static readonly string[] VillaB = ["1512917774080-9991f1c4c750", "1600210492486-724fe5c67fb0", "1600566753190-17f0baa2a6c3", "1484154218962-a197022b5858"];
    private static readonly string[] HouseA = ["1600596542815-ffad4c1539a9", "1600585154340-be6161a56a0c", "1600607687939-ce8a6c25118c", "1493809842364-78817add7ffb"];
    private static readonly string[] HouseB = ["1580587771525-78b9dba3b914", "1564013799919-ab600027ffc6", "1560448204-e02f11c3d0e2", "1505691938895-1758d7feb511"];
    private static readonly string[] Office = ["1486406146926-c627a92ad1ab", "1497366216548-37526070297c", "1497366811353-6870744d04b2"];
    private static readonly string[] Shop = ["1441986300917-64674bd600d8", "1486406146926-c627a92ad1ab"];
    private static readonly string[] Land = ["1500382017468-9049fed747ef"];

    private static readonly string[] Residential = ["Parking", "Lift", "Power Backup", "24x7 Security", "CCTV", "Gas Pipeline", "Intercom"];
    private static readonly string[] Lifestyle = ["Gym", "Swimming Pool", "Club House", "Children's Play Area", "Garden", "Jogging Track"];
    private static readonly string[] Commercial = ["Parking", "Lift", "Power Backup", "24x7 Security", "CCTV", "Fire Safety", "Conference Room", "Cafeteria", "Visitor Parking"];

    private static string[] Combine(params string[][] sets) => sets.SelectMany(s => s).Distinct().ToArray();

    public static readonly PropertySeed[] Properties =
    [
        new("Premium 2 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 5_250_000, 1250, 2, 2, 5, 12, 1, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2024, "Bopal", "Shivalik Sharda Harmony, Bopal–Ghuma Road, Bopal", 0, PropertyStatus.Available, true, true, false, null, "East",
            AptA, Combine(Residential, ["Gym", "Swimming Pool", "Club House", "Children's Play Area", "Garden"]),
            "A beautiful 2 BHK apartment in the prime area of Bopal with modern amenities and excellent connectivity. The east-facing home gets abundant morning light, has a modular kitchen with chimney, vitrified flooring throughout and a spacious balcony overlooking the landscaped podium garden. Ideal for families and investment.", 6),
        new("3 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 6_800_000, 1500, 3, 3, 8, 14, 1, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2023, "Shela", "Applewoods Township, Sardar Patel Ring Road, Shela", 0, PropertyStatus.Available, true, true, false, null, "North-East",
            AptB, Combine(Residential, Lifestyle),
            "Spacious 3 BHK in Applewoods township with three bedrooms, three bathrooms and two balconies. The society offers a large central garden, clubhouse with pool and gym, and is minutes from the Ring Road and upcoming schools in Shela.", 12),
        new("4 BHK Villa", PropertyType.Villa, PropertyPurpose.Sale, 12_500_000, 2800, 4, 4, 0, 2, 2, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2022, "SG Highway", "Sobo Center Lane, off SG Highway, Gota–Sarkhej stretch", 1, PropertyStatus.Available, true, true, false, null, "West",
            VillaA, Combine(Residential, ["Swimming Pool", "Garden", "Club House", "Solar Panels"]),
            "A fully furnished duplex villa with private garden, double-height living room and Italian marble flooring. Every bedroom has an attached bathroom and wardrobes; the terrace has a sit-out with city views. Gated community with only 42 villas.", 3),
        new("Office Space", PropertyType.Office, PropertyPurpose.Sale, 17_500_000, 2000, null, 2, 9, 14, 3, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2021, "Prahlad Nagar", "Titanium City Centre, 100 Ft Road, Prahlad Nagar", 2, PropertyStatus.Available, true, true, false, null, "North",
            Office, Commercial,
            "Grade-A furnished office on the 9th floor of Titanium City Centre with 28 workstations, 2 cabins, a conference room and pantry. Dedicated parking for three cars, 100% power backup and high-speed lifts. Walking distance from Prahlad Nagar garden and corporate road.", 9),
        new("3 BHK Apartment for Rent", PropertyType.Apartment, PropertyPurpose.Rent, 25_000, 1500, 3, 2, 6, 10, 1, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2020, "Shela", "Sky City, Shela–Bopal Road, Shela", 3, PropertyStatus.Available, true, false, false, null, "East",
            AptC, Combine(Residential, ["Gym", "Children's Play Area", "Garden"]),
            "Well-maintained 3 BHK available for families on rent. Semi-furnished with wardrobes, fans, lights and a modular kitchen. Society has gym, play area and 24x7 security. Two months' deposit; available for immediate possession.", 4),
        new("3 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 7_200_000, 1600, 3, 3, 4, 11, 1, FurnishingType.Unfurnished,
            PossessionStatus.ReadyToMove, 2024, "Gota", "Vandematram City Road, near SG Highway, Gota", 4, PropertyStatus.Available, true, false, false, null, "South",
            AptD, Combine(Residential, ["Gym", "Club House", "Garden"]),
            "Brand-new 3 BHK in a premium Gota project with large windows, a utility area and two covered balconies. Excellent access to SG Highway, Vaishnodevi Circle and the Science City belt.", 18),
        new("2 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 4_800_000, 1100, 2, 2, 3, 7, 1, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2019, "Chandkheda", "Shubh Residency, IOC Road, Chandkheda", 4, PropertyStatus.Available, true, false, false, null, "East",
            AptB, Residential,
            "Affordable 2 BHK close to Chandkheda metro corridor and ONGC township. Includes wardrobes, kitchen trolleys and covered parking. Good rental yield for investors.", 25),
        new("Luxury 4 BHK Penthouse", PropertyType.Penthouse, PropertyPurpose.Sale, 24_000_000, 4200, 4, 5, 18, 18, 3, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2023, "Satellite", "Shilp Zaveri, Jodhpur Cross Road, Satellite", 1, PropertyStatus.Available, true, true, false, null, "North-East",
            VillaB, Combine(Residential, Lifestyle, ["Solar Panels"]),
            "Sky penthouse with a private terrace garden, plunge pool and panoramic city views. Designer interiors, home automation, a private lift lobby and three reserved parking slots.", 2),
        new("Residential Plot (300 sq.yd)", PropertyType.Plot, PropertyPurpose.Sale, 8_500_000, 2700, null, null, null, null, null, null,
            PossessionStatus.ReadyToMove, null, "Shela", "Shela–Telav Road, opposite Club O7, Shela", 5, PropertyStatus.Available, true, false, false, null, "North",
            Land, ["24x7 Security", "Garden", "Gas Pipeline"],
            "NA/NOC-cleared residential plot in a gated plotting scheme with internal RCC roads, underground drainage and street lighting. Clear title, ready for immediate construction.", 30),
        new("Showroom on SG Highway", PropertyType.Shop, PropertyPurpose.Rent, 85_000, 1800, null, 1, 0, 6, 4, FurnishingType.Unfurnished,
            PossessionStatus.ReadyToMove, 2018, "SG Highway", "Ground floor, Iscon Elegance, SG Highway", 2, PropertyStatus.Available, true, false, false, null, "East",
            Shop, Combine(Commercial, ["Visitor Parking"]),
            "High-street showroom with 40 ft frontage on SG Highway, double-height glazing and ample visitor parking. Suitable for automobile, furniture or lifestyle brands.", 7),
        new("1 BHK Apartment for Rent", PropertyType.Apartment, PropertyPurpose.Rent, 12_000, 650, 1, 1, 2, 7, 1, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2018, "Gota", "Sentosa Heights, Gota Cross Road", 3, PropertyStatus.Available, false, false, false, null, "West",
            AptC, ["Parking", "Lift", "24x7 Security", "Power Backup"],
            "Fully furnished 1 BHK ideal for working professionals — bed, sofa, fridge, washing machine and AC included. Close to Gota flyover and SG Highway offices.", 10),
        new("Independent House with Garden", PropertyType.IndependentHouse, PropertyPurpose.Sale, 31_000_000, 3600, 5, 5, 0, 2, 2, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2016, "Thaltej", "Shivam Bungalows, near Thaltej Cross Road", 1, PropertyStatus.Available, true, true, false, null, "East",
            HouseA, ["Parking", "24x7 Security", "Garden", "Power Backup", "CCTV", "Solar Panels"],
            "Independent 5 BHK bungalow on a 500 sq.yd plot in one of Thaltej's most sought-after societies. Large front lawn, servant quarters and a home office. Walk to Thaltej metro and Palladium Mall.", 15),
        new("2 BHK Apartment for Rent", PropertyType.Apartment, PropertyPurpose.Rent, 28_000, 1150, 2, 2, 7, 12, 1, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2021, "Vastrapur", "Swati Crimson, Vastrapur Lake Road", 3, PropertyStatus.Available, true, false, false, null, "North",
            AptA, Combine(Residential, ["Gym", "Garden"]),
            "Lake-facing fully furnished 2 BHK with ACs in every room, modular kitchen and premium fittings. Walking distance to Ahmedabad One mall and IIM Road.", 5),
        new("Office for Lease near Science City", PropertyType.Office, PropertyPurpose.Rent, 110_000, 2400, null, 2, 5, 12, 4, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2022, "Science City", "Shaligram Corporates, Science City Road", 2, PropertyStatus.Available, true, false, false, null, "South",
            Office, Commercial,
            "Plug-and-play office with 40 workstations, 3 cabins, a 10-seater conference room and server room. Building has cafeteria, ample parking and 24x7 security.", 11),
        new("Skyline 3 BHK (New Launch)", PropertyType.Apartment, PropertyPurpose.Sale, 9_500_000, 1850, 3, 3, 12, 22, 2, FurnishingType.Unfurnished,
            PossessionStatus.UnderConstruction, null, "Science City", "Skyline Residency, Science City Road, Sola", 0, PropertyStatus.Available, true, true, true, "Skyline Residency", "North-East",
            AptD, Combine(Residential, Lifestyle, ["Multipurpose Hall", "Rainwater Harvesting"]),
            "RERA-registered new launch with sky-lounge, infinity pool and 70% open space. Large 3 BHK with a deck balcony, separate utility and a powder room. Flexible construction-linked payment plan.", 1),
        new("Garden Villas 4 BHK (New Launch)", PropertyType.Villa, PropertyPurpose.Sale, 18_500_000, 3200, 4, 5, 0, 3, 2, FurnishingType.Unfurnished,
            PossessionStatus.UnderConstruction, null, "Shela", "Garden Villas, Shela–Sanand Road", 1, PropertyStatus.Available, true, true, true, "Garden Villas", "East",
            VillaB, Combine(Residential, Lifestyle, ["Solar Panels", "Rainwater Harvesting"]),
            "Tri-level villas with private lift provision, a landscaped backyard and a 6,000 sq.ft clubhouse. Only 64 units on 12 acres. Possession in 2027.", 8),
        new("3 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 14_500_000, 2100, 3, 3, 10, 13, 2, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2022, "Prahlad Nagar", "Pinnacle Heights, Prahlad Nagar Garden Road", 0, PropertyStatus.Available, true, false, false, null, "North",
            AptB, Combine(Residential, ["Gym", "Swimming Pool", "Club House"]),
            "Garden-facing 3 BHK on a high floor with a large living-dining, a study corner and two covered parking slots. Prime Prahlad Nagar address close to corporate offices.", 20),
        new("2 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 7_800_000, 1300, 2, 2, 6, 10, 1, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2017, "Satellite", "Sapphire Towers, Shyamal Cross Road, Satellite", 4, PropertyStatus.Available, false, false, false, null, "West",
            AptC, Residential,
            "Renovated, fully furnished 2 BHK in an established Satellite society — walking distance to schools, Shyamal market and BRTS.", 35),
        new("Residential Plot (200 sq.yd)", PropertyType.Plot, PropertyPurpose.Sale, 6_200_000, 1800, null, null, null, null, null, null,
            PossessionStatus.ReadyToMove, null, "Gota", "Gota–Ognaj Road, near Ring Road", 5, PropertyStatus.Available, true, false, false, null, "East",
            Land, ["24x7 Security", "Garden"],
            "Corner plot in an approved scheme with 9 m internal roads, water and drainage lines. Excellent appreciation potential along the Ring Road growth corridor.", 40),
        new("3 BHK Apartment for Rent", PropertyType.Apartment, PropertyPurpose.Rent, 45_000, 1900, 3, 3, 9, 14, 2, FurnishingType.FullyFurnished,
            PossessionStatus.ReadyToMove, 2021, "Thaltej", "Shaligram Lakeview, Thaltej–Shilaj Road", 3, PropertyStatus.Available, true, true, false, null, "North-East",
            AptA, Combine(Residential, Lifestyle),
            "Premium fully furnished 3 BHK with lake views, Italian kitchen and ACs in all rooms. Society has a pool, gym and indoor games. Preferred for corporate leases.", 6),
        new("2 BHK Apartment (New Launch)", PropertyType.Apartment, PropertyPurpose.Sale, 4_200_000, 1050, 2, 2, 5, 13, 1, FurnishingType.Unfurnished,
            PossessionStatus.UnderConstruction, null, "Chandkheda", "Swastik Greens, Chandkheda–Motera Road", 4, PropertyStatus.Available, true, false, true, "Swastik Greens", "South",
            AptD, Combine(Residential, ["Garden", "Children's Play Area"]),
            "Affordable new-launch 2 BHK near Motera stadium metro with PMAY benefits for eligible buyers. Possession December 2027.", 14),
        new("Office Space", PropertyType.Office, PropertyPurpose.Sale, 9_500_000, 1200, null, 1, 7, 12, 2, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2020, "Thaltej", "Shapath Hexa, SG Highway, Thaltej", 2, PropertyStatus.Available, true, false, false, null, "West",
            Office, Commercial,
            "Bare-shell-plus office with false ceiling, washroom and pantry. Ideal for CA, legal or IT firms. Highway-facing building with good signage visibility.", 22),
        new("Retail Shop", PropertyType.Shop, PropertyPurpose.Sale, 5_800_000, 450, null, null, 0, 4, 1, FurnishingType.Unfurnished,
            PossessionStatus.ReadyToMove, 2019, "South Bopal", "Iscon Platinum, Bopal–Ambli Road, South Bopal", 0, PropertyStatus.Available, false, false, false, null, "North",
            Shop, ["Parking", "24x7 Security", "CCTV", "Power Backup"],
            "Ground-floor shop in a busy commercial complex at Bopal–Ambli road junction. High footfall, suitable for pharmacy, cafe or salon.", 28),
        new("3 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 6_500_000, 1450, 3, 2, 2, 8, 1, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2018, "South Bopal", "Orchid Harmony, South Bopal", 0, PropertyStatus.Sold, true, false, false, null, "East",
            AptC, Residential,
            "Sold — a well-planned 3 BHK in South Bopal with a sunny balcony and modular kitchen.", 90),
        new("2 BHK Apartment for Rent", PropertyType.Apartment, PropertyPurpose.Rent, 18_000, 1050, 2, 2, 4, 9, 1, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2019, "Navrangpura", "Sharnam Apartments, near Commerce Six Roads, Navrangpura", 3, PropertyStatus.Rented, true, false, false, null, "North",
            AptB, Residential,
            "Rented — central Navrangpura 2 BHK near Commerce Six Roads metro.", 75),
        new("4 BHK Villa", PropertyType.Villa, PropertyPurpose.Sale, 15_000_000, 3000, 4, 4, 0, 2, 2, FurnishingType.SemiFurnished,
            PossessionStatus.ReadyToMove, 2019, "Bopal", "Sun Villas, Bopal–Shilaj Road", 1, PropertyStatus.Sold, true, false, false, null, "North",
            HouseB, Combine(Residential, ["Garden", "Club House"]),
            "Sold — corner villa with a private garden in a gated Bopal community.", 120),
        new("Warehouse near Gota Ring Road", PropertyType.Warehouse, PropertyPurpose.Rent, 95_000, 6000, null, 1, 0, 1, 6, null,
            PossessionStatus.ReadyToMove, 2017, "Gota", "Ognaj Logistics Park, SP Ring Road", 2, PropertyStatus.Inactive, false, false, false, null, "South",
            Shop, ["Parking", "24x7 Security", "CCTV", "Fire Safety"],
            "Temporarily withdrawn by owner. 6,000 sq.ft warehouse with 30 ft height and truck access from the Ring Road.", 60),
        new("2 BHK Apartment", PropertyType.Apartment, PropertyPurpose.Sale, 5_600_000, 1180, 2, 2, 9, 12, 1, FurnishingType.Unfurnished,
            PossessionStatus.ReadyToMove, 2025, "Bopal", "Aaryan Eminence, Bopal Ghuma Road", 0, PropertyStatus.Draft, false, false, false, null, "East",
            AptA, Residential,
            "Draft listing awaiting photos and verification — a brand new 2 BHK with clubhouse access in Bopal.", 0),
    ];

    public sealed record CustomerSeed(string Name, string Phone, string Email, CustomerType Type, string Requirement, decimal? Min, decimal? Max, string Location, PropertyType? PType, int? Bhk, LeadSource Source, int AgentIndex);

    public static readonly CustomerSeed[] Customers =
    [
        new("Rahul Patel", "+91 98240 12345", "rahul.patel@gmail.com", CustomerType.Buyer, "2 BHK in Bopal", 4_500_000, 5_500_000, "Bopal", PropertyType.Apartment, 2, LeadSource.Website, 0),
        new("Neha Shah", "+91 99250 23456", "neha.shah@yahoo.in", CustomerType.Buyer, "3 BHK in Shela", 6_500_000, 7_500_000, "Shela", PropertyType.Apartment, 3, LeadSource.Google, 0),
        new("Amit Kumar", "+91 97140 34567", "amit.kumar@outlook.com", CustomerType.Buyer, "Villa on SG Highway", 9_000_000, 13_000_000, "SG Highway", PropertyType.Villa, 4, LeadSource.Direct, 1),
        new("Pooja Desai", "+91 90990 45678", "pooja.desai@gmail.com", CustomerType.Buyer, "2 BHK in Gota", 4_000_000, 4_500_000, "Gota", PropertyType.Apartment, 2, LeadSource.Website, 4),
        new("Karan Mehta", "+91 98980 56789", "karan@mehtaventures.in", CustomerType.Investor, "Office space", 12_000_000, 18_000_000, "Prahlad Nagar", PropertyType.Office, null, LeadSource.Referral, 2),
        new("Vikram Solanki", "+91 94270 67890", "vikram.solanki@gmail.com", CustomerType.Tenant, "3 BHK on rent near Shela", 20_000, 30_000, "Shela", PropertyType.Apartment, 3, LeadSource.WhatsApp, 3),
        new("Jinal Thakkar", "+91 99790 78901", "jinal.thakkar@gmail.com", CustomerType.Buyer, "Penthouse or luxury 4 BHK", 20_000_000, 28_000_000, "Satellite", PropertyType.Penthouse, 4, LeadSource.PropertyPortal, 1),
        new("Manish Agarwal", "+91 98250 89012", "manish.agarwal@agarwalgroup.in", CustomerType.Tenant, "Showroom on SG Highway", 70_000, 1_00_000, "SG Highway", PropertyType.Shop, null, LeadSource.Google, 2),
        new("Sneha Iyer", "+91 90330 90123", "sneha.iyer@infosys.com", CustomerType.Tenant, "Furnished 2 BHK near Vastrapur", 22_000, 30_000, "Vastrapur", PropertyType.Apartment, 2, LeadSource.Website, 3),
        new("Dhruv Chauhan", "+91 97250 01234", "dhruv.chauhan@gmail.com", CustomerType.Investor, "Residential plot for investment", 5_000_000, 9_000_000, "Shela", PropertyType.Plot, null, LeadSource.Facebook, 5),
        new("Foram Vyas", "+91 98790 11122", "foram.vyas@gmail.com", CustomerType.Buyer, "New launch 3 BHK", 8_500_000, 10_000_000, "Science City", PropertyType.Apartment, 3, LeadSource.Website, 0),
        new("Ankit Jain", "+91 99980 22233", "ankit.jain@jainexports.com", CustomerType.Buyer, "Independent bungalow in Thaltej", 25_000_000, 32_000_000, "Thaltej", PropertyType.IndependentHouse, 5, LeadSource.Referral, 1),
        new("Bhavesh Prajapati", "+91 94090 33344", "bhavesh.prajapati@gmail.com", CustomerType.Seller, "Wants to sell 3 BHK in Chandkheda", null, 6_000_000, "Chandkheda", PropertyType.Apartment, 3, LeadSource.Website, 4),
        new("Meera Pillai", "+91 90160 44455", "meera.pillai@tcs.com", CustomerType.Tenant, "1 BHK furnished near Gota", 10_000, 14_000, "Gota", PropertyType.Apartment, 1, LeadSource.WhatsApp, 3),
        new("Harsh Vaghela", "+91 98984 55566", "harsh.vaghela@gmail.com", CustomerType.Buyer, "2 BHK under 50 lakh", 4_000_000, 5_000_000, "Chandkheda", PropertyType.Apartment, 2, LeadSource.Google, 4),
        new("Riya Kapadia", "+91 99099 66677", "riya.kapadia@gmail.com", CustomerType.Buyer, "3 BHK in Prahlad Nagar", 12_000_000, 15_000_000, "Prahlad Nagar", PropertyType.Apartment, 3, LeadSource.Direct, 0),
        new("Tejas Rana", "+91 97370 77788", "tejas.rana@gmail.com", CustomerType.Tenant, "2 BHK on rent in Navrangpura", 15_000, 20_000, "Navrangpura", PropertyType.Apartment, 2, LeadSource.PropertyPortal, 3),
        new("Kavya Shah", "+91 98795 88899", "kavya.shah@gmail.com", CustomerType.Buyer, "Villa in Bopal", 13_000_000, 16_000_000, "Bopal", PropertyType.Villa, 4, LeadSource.Referral, 1),
    ];
}
