const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { setFlash } = require('../middleware/flash');
const { buildWhatsAppLink } = require('../services/whatsappHelper');

const router = express.Router();

router.get('/find-pg', async (req, res) => {
    const city = String(req.query.city || '').trim();
    const sharing = String(req.query.sharing || '').trim();
    const availableOnly = req.query.availableOnly === 'true';

    try {
        const api = createApiClient();
        const { data } = await api.get('/api/public/pgs', {
            params: {
                ...(city ? { city } : {}),
                ...(sharing ? { sharing } : {}),
                ...(availableOnly ? { availableOnly: true } : {})
            }
        });

        return res.render('public/find-pg', {
            title: 'Find a PG — PGMS Directory',
            listings: data || [],
            filters: { city, sharing, availableOnly }
        });
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to load PG directory right now.'));
        return res.render('public/find-pg', {
            title: 'Find a PG — PGMS Directory',
            listings: [],
            filters: { city, sharing, availableOnly }
        });
    }
});

router.get('/join/:propertyCode', async (req, res) => {
    const propertyCode = String(req.params.propertyCode || '').trim();
    const submitted = req.query.submitted === 'true';
    const guestEmail = req.query.email ? String(req.query.email) : '';
    const bedLabel = req.query.bed ? String(req.query.bed) : '';

    try {
        const api = createApiClient();
        const { data } = await api.get(`/api/public/pgs/${encodeURIComponent(propertyCode)}`);

        return res.render('public/join-pg', {
            title: `Join ${data.name} — QR Self-Onboarding`,
            pg: data,
            submitted,
            submittedInfo: submitted ? { email: guestEmail, bedLabel } : null,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/join-pg', {
            title: 'PG Onboarding Not Found',
            pg: null,
            submitted: false,
            submittedInfo: null,
            errorMessage: extractApiError(err, `PG property code "${propertyCode}" was not found.`)
        });
    }
});

router.post('/join/:propertyCode', async (req, res) => {
    const propertyCode = String(req.params.propertyCode || '').trim();
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/join/${encodeURIComponent(propertyCode)}`, {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password || null,
            dateOfBirth: req.body.dateOfBirth || null,
            idProofNumber: req.body.idProofNumber || null,
            preferredBedId: req.body.preferredBedId ? Number(req.body.preferredBedId) : null,
            expectedCheckInDate: req.body.expectedCheckInDate || null,
            notes: req.body.notes || null
        });

        setFlash(res, 'success', data.message || 'Onboarding request submitted! Pending PG verification.');
        const bedParam = data.selectedBedLabel ? `&bed=${encodeURIComponent(data.selectedBedLabel)}` : '';
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}?submitted=true&email=${encodeURIComponent(req.body.email || '')}${bedParam}`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to submit onboarding form.'));
        return res.redirect(`/join/${encodeURIComponent(propertyCode)}`);
    }
});

// Two-Mode Guest Self-Onboarding by Token
router.get('/onboard/:token', async (req, res) => {
    const token = String(req.params.token || '').trim();
    const completed = req.query.completed === 'true';
    const payUrl = req.query.payUrl ? String(req.query.payUrl) : '';
    const invoiceId = req.query.invoiceId ? String(req.query.invoiceId) : '';
    const frontendBaseUrl = `${req.protocol}://${req.get('host')}`;
    const api = createApiClient();

    try {
        const { data } = await api.get(`/api/public/onboard/${encodeURIComponent(token)}`, {
            params: { frontendBaseUrl }
        });
        const resolvedInvoiceId = invoiceId || data.initialInvoiceId || '';
        const directPayUrl = resolvedInvoiceId
            ? `${frontendBaseUrl}/pay/${resolvedInvoiceId}`
            : (data.directPayPageUrl || payUrl || '');
        const guestPhone = (req.query.phone ? String(req.query.phone) : '') || data.guestPhone || data.whatsAppNumber;
        const waPaymentMsg = `PG Payment Link - ${data.propertyName} (Room ${data.roomNumber}-${data.bedLabel}): Total Amount Payable INR ${Number(data.totalPayableAmount).toFixed(2)}. Complete your payment online here: ${directPayUrl}`;
        const whatsappPaymentShareUrl = (req.query.waShare ? String(req.query.waShare) : '')
            || data.whatsappShareUrl
            || (directPayUrl ? buildWhatsAppLink(guestPhone, waPaymentMsg) : '');

        return res.render('public/onboard-guest', {
            title: `Guest Self-Onboarding · ${data.propertyName}`,
            invite: data,
            completed: completed || data.onboardingStatus === 'Completed',
            payUrl: payUrl || data.checkoutPaymentUrl || directPayUrl,
            directPayUrl,
            whatsappPaymentShareUrl,
            invoiceId: resolvedInvoiceId,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/onboard-guest', {
            title: 'Onboarding Link Invalid',
            invite: null,
            completed: false,
            payUrl: '',
            directPayUrl: '',
            whatsappPaymentShareUrl: '',
            invoiceId: '',
            errorMessage: extractApiError(err, 'This onboarding link is invalid or has expired.')
        });
    }
});

router.post('/onboard/:token', async (req, res) => {
    const token = String(req.params.token || '').trim();
    const frontendBaseUrl = `${req.protocol}://${req.get('host')}`;
    const api = createApiClient();
    let idProofUrl = String(req.body.idProofUrl || '').trim();
    const base64Data = String(req.body.idProofImageBase64 || '').trim();

    try {
        if (base64Data) {
            const match = /^data:image\/(png|jpeg|jpg|webp|gif);base64,([A-Za-z0-9+/=]+)$/i.exec(base64Data);
            if (!match) {
                setFlash(res, 'danger', 'Uploaded ID proof must be a valid PNG, JPG, WEBP, or GIF image.');
                return res.redirect(`/onboard/${encodeURIComponent(token)}`);
            }
            const ext = match[1].toLowerCase() === 'jpeg' ? 'jpg' : match[1].toLowerCase();
            const buffer = Buffer.from(match[2], 'base64');
            if (buffer.length > 3 * 1024 * 1024) {
                setFlash(res, 'danger', 'ID proof image must be smaller than 3 MB.');
                return res.redirect(`/onboard/${encodeURIComponent(token)}`);
            }
            const uploadsDir = path.join(__dirname, '..', 'public', 'uploads', 'idproofs');
            fs.mkdirSync(uploadsDir, { recursive: true });
            const filename = `idproof-${Date.now()}-${crypto.randomBytes(4).toString('hex')}.${ext}`;
            fs.writeFileSync(path.join(uploadsDir, filename), buffer);
            idProofUrl = `/uploads/idproofs/${filename}`;
        }

        const { data } = await api.post(`/api/public/onboard/${encodeURIComponent(token)}`, {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password || null,
            dateOfBirth: req.body.dateOfBirth,
            gender: req.body.gender,
            permanentAddress: req.body.permanentAddress,
            occupationOrCollege: req.body.occupationOrCollege,
            emergencyContactName: req.body.emergencyContactName,
            emergencyContactPhone: req.body.emergencyContactPhone,
            idProofType: req.body.idProofType,
            idProofNumber: req.body.idProofNumber,
            idProofUrl: idProofUrl || null,
            frontendBaseUrl
        });

        setFlash(res, 'success', data.message || 'Registration complete! Pay online below or save your payment link on WhatsApp.');
        const directPayUrl = data.directPayPageUrl || `${frontendBaseUrl}/pay/${data.invoiceId}`;
        const payParam = encodeURIComponent(directPayUrl);
        const waShareParam = data.whatsappShareUrl ? `&waShare=${encodeURIComponent(data.whatsappShareUrl)}` : '';
        const phoneParam = req.body.phone ? `&phone=${encodeURIComponent(req.body.phone)}` : '';
        return res.redirect(`/onboard/${encodeURIComponent(token)}?completed=true&invoiceId=${data.invoiceId}&payUrl=${payParam}${phoneParam}${waShareParam}`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to complete self-onboarding.'));
        return res.redirect(`/onboard/${encodeURIComponent(token)}`);
    }
});

// Direct Public Checkout Page for Initial Onboarding / Rent Invoice
router.get('/pay/:invoiceId', async (req, res) => {
    const invoiceId = Number(req.params.invoiceId);
    const linkId = String(req.query.link_id || req.query.linkId || '').trim();
    const api = createApiClient();

    try {
        if (linkId) {
            try {
                const { data: verifyRes } = await api.post(`/api/public/pay/${invoiceId}/verify-cashfree`, { orderId: linkId });
                if (verifyRes.status === 'paid' || verifyRes.status === 'already_processed') {
                    setFlash(res, 'success', `Payment confirmed (${verifyRes.paymentId || linkId})! Invoice is now ${verifyRes.invoiceStatus}.`);
                } else {
                    setFlash(res, 'warning', `Cashfree payment status: ${verifyRes.orderStatus || 'PENDING'}.`);
                }
            } catch (vErr) {
                setFlash(res, 'warning', extractApiError(vErr, 'Could not verify Cashfree payment status yet.'));
            }
        }

        const { data } = await api.get(`/api/public/pay/${invoiceId}`);
        return res.render('public/pay-invoice', {
            title: `Pay Invoice #${invoiceId} · ${data.propertyName}`,
            invoice: data,
            errorMessage: null
        });
    } catch (err) {
        return res.status(err.response?.status || 404).render('public/pay-invoice', {
            title: 'Invoice Not Found',
            invoice: null,
            errorMessage: extractApiError(err, 'Invoice could not be loaded.')
        });
    }
});

router.post('/pay/:invoiceId/cashfree-link', async (req, res) => {
    const invoiceId = Number(req.params.invoiceId);
    const frontendBaseUrl = `${req.protocol}://${req.get('host')}`;
    const api = createApiClient();

    try {
        const { data } = await api.post(`/api/public/pay/${invoiceId}/cashfree-link`, null, {
            params: { frontendBaseUrl }
        });
        if (data.linkUrl) {
            return res.redirect(data.linkUrl);
        }
        setFlash(res, 'warning', 'Payment link was created without a redirect URL.');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Unable to generate Cashfree payment link.'));
    }

    return res.redirect(`/pay/${invoiceId}`);
});

module.exports = router;
