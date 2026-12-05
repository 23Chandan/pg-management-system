function normalizeWhatsAppPhone(phone) {
    let cleanPhone = String(phone || '')
        .replace(/[\s+\-()]/g, '')
        .replace(/\D/g, '');

    if (cleanPhone.length === 11 && cleanPhone.startsWith('0')) {
        cleanPhone = cleanPhone.slice(1);
    }

    if (cleanPhone.length === 10) {
        cleanPhone = `91${cleanPhone}`;
    }

    return cleanPhone;
}

function buildWhatsAppLink(phone, message) {
    const cleanPhone = normalizeWhatsAppPhone(phone);
    if (!cleanPhone) {
        return '';
    }
    return `https://wa.me/${cleanPhone}?text=${encodeURIComponent(String(message || ''))}`;
}

module.exports = {
    normalizeWhatsAppPhone,
    buildWhatsAppLink
};
