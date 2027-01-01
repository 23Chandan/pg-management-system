const axios = require('axios');

const PLACES_CACHE_TTL_MS = 15 * 60 * 1000;
const placesCache = new Map();

const CURATED_GOOGLE_MAPS_PGS = [
    {
        name: 'Shreeji Boys PG & Hostel',
        address: 'Near HL College, Navrangpura, Ahmedabad, Gujarat - 380009',
        city: 'Ahmedabad',
        pgType: 'Boys',
        startingRent: 8000,
        availableBeds: null,
        rating: 4.5,
        amenities: ['Wi-Fi', 'AC Rooms', '3 Meals', 'Laundry', 'CCTV'],
        listingType: 'GoogleMaps',
        externalUrl: 'https://www.google.com/maps/search/?api=1&query=Shreeji+Boys+PG+Navrangpura+Ahmedabad'
    },
    {
        name: 'Saraswati Girls Paying Guest',
        address: 'Vijay Cross Road, Navrangpura, Ahmedabad, Gujarat - 380009',
        city: 'Ahmedabad',
        pgType: 'Girls',
        startingRent: 7500,
        availableBeds: null,
        rating: 4.7,
        amenities: ['Wi-Fi', '24x7 Security', 'Home-style Meals', 'RO Water', 'Housekeeping'],
        listingType: 'GoogleMaps',
        externalUrl: 'https://www.google.com/maps/search/?api=1&query=Saraswati+Girls+PG+Vijay+Cross+Road+Ahmedabad'
    },
    {
        name: 'UrbanNest Co-Living & PG',
        address: 'Ankur Char Rasta, Naranpura, Ahmedabad, Gujarat - 380013',
        city: 'Ahmedabad',
        pgType: 'Co-living',
        startingRent: 9500,
        availableBeds: null,
        rating: 4.6,
        amenities: ['High-Speed Wi-Fi', 'AC', 'Power Backup', 'Parking', 'Biometric Entry'],
        listingType: 'GoogleMaps',
        externalUrl: 'https://www.google.com/maps/search/?api=1&query=UrbanNest+Co-Living+Naranpura+Ahmedabad'
    },
    {
        name: 'Aashirwad Boys PG',
        address: 'Near IIM Road, Vastrapur, Ahmedabad, Gujarat - 380015',
        city: 'Ahmedabad',
        pgType: 'Boys',
        startingRent: 8500,
        availableBeds: null,
        rating: 4.4,
        amenities: ['Wi-Fi', 'Meals Included', 'Attached Bath', 'Two-Wheeler Parking'],
        listingType: 'GoogleMaps',
        externalUrl: 'https://www.google.com/maps/search/?api=1&query=Aashirwad+Boys+PG+Vastrapur+Ahmedabad'
    },
    {
        name: 'Navkar Residency Girls PG',
        address: 'Jodhpur Cross Road, Satellite, Ahmedabad, Gujarat - 380015',
        city: 'Ahmedabad',
        pgType: 'Girls',
        startingRent: 9000,
        availableBeds: null,
        rating: 4.8,
        amenities: ['AC Rooms', 'CCTV', 'Meals', 'Wi-Fi', 'Warden On-Site'],
        listingType: 'GoogleMaps',
        externalUrl: 'https://www.google.com/maps/search/?api=1&query=Navkar+Residency+Girls+PG+Satellite+Ahmedabad'
    },
    {
        name: 'MetroHub Co-Living Stay',
        address: 'Near Gujarat University, Paldi, Ahmedabad, Gujarat - 380007',
        city: 'Ahmedabad',
        pgType: 'Co-living',
        startingRent: 7000,
        availableBeds: null,
        rating: 4.3,
        amenities: ['Wi-Fi', 'Housekeeping', 'RO Water', 'CCTV'],
        listingType: 'GoogleMaps',
        externalUrl: 'https://www.google.com/maps/search/?api=1&query=MetroHub+Co-Living+Paldi+Ahmedabad'
    }
];

function inferPgType(name) {
    const n = String(name || '').toLowerCase();
    if (n.includes('girl') || n.includes('ladies') || n.includes('women')) return 'Girls';
    if (n.includes('boy') || n.includes('gents') || n.includes('men')) return 'Boys';
    return 'Co-living';
}

function filterListings(items, { search = '', pgType = 'All', maxRent = null } = {}) {
    const q = String(search || '').trim().toLowerCase();
    const t = String(pgType || 'All').trim();
    const cap = maxRent && Number(maxRent) > 0 ? Number(maxRent) : null;

    return items.filter((item) => {
        if (q) {
            const hay = `${item.name} ${item.address} ${item.city}`.toLowerCase();
            if (!hay.includes(q)) return false;
        }
        if (t && t !== 'All' && String(item.pgType || '').toLowerCase() !== t.toLowerCase()) {
            return false;
        }
        if (cap && item.startingRent != null && Number(item.startingRent) > cap) {
            return false;
        }
        return true;
    });
}

async function getGoogleMapsPgListings({ search = '', pgType = 'All', maxRent = null } = {}) {
    const apiKey = (process.env.GOOGLE_MAPS_API_KEY || '').trim();
    if (!apiKey) {
        return filterListings(CURATED_GOOGLE_MAPS_PGS, { search, pgType, maxRent });
    }

    const queryText = search ? `PG paying guest ${search}` : 'PG paying guest Ahmedabad';
    const cacheKey = queryText.toLowerCase();
    const cached = placesCache.get(cacheKey);
    if (cached && cached.expiresAt > Date.now()) {
        return filterListings(cached.items, { search, pgType, maxRent });
    }

    try {
        const { data } = await axios.get('https://maps.googleapis.com/maps/api/place/textsearch/json', {
            params: { query: queryText, key: apiKey },
            timeout: 5000
        });
        const results = Array.isArray(data?.results) ? data.results.slice(0, 9) : [];
        const mapped = results.map((place) => ({
            name: place.name || 'PG Accommodation',
            address: place.formatted_address || '',
            city: search || 'Ahmedabad',
            pgType: inferPgType(place.name),
            startingRent: null,
            availableBeds: null,
            rating: place.rating || null,
            amenities: ['Google Maps Listed'],
            listingType: 'GoogleMaps',
            externalUrl: `https://www.google.com/maps/place/?q=place_id:${encodeURIComponent(place.place_id || '')}`
        }));

        placesCache.set(cacheKey, { items: mapped, expiresAt: Date.now() + PLACES_CACHE_TTL_MS });
        return filterListings(mapped, { search, pgType, maxRent });
    } catch {
        return filterListings(CURATED_GOOGLE_MAPS_PGS, { search, pgType, maxRent });
    }
}

module.exports = {
    getGoogleMapsPgListings
};
