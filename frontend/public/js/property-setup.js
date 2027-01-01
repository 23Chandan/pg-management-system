(function () {
    'use strict';

    function deriveSharingLabel(hasBeds, bedCount) {
        if (!hasBeds || bedCount <= 0) return 'Common Area';
        if (bedCount === 1) return 'Single';
        if (bedCount === 2) return 'Double';
        if (bedCount === 3) return 'Triple';
        return `${bedCount}-Sharing`;
    }

    function defaultFloorLabel(level) {
        if (level === 0) return 'Ground';
        if (level < 0) return `Basement ${Math.abs(level)}`;
        return `Floor ${level}`;
    }

    function defaultBedLabel(index) {
        return index >= 0 && index < 26 ? String.fromCharCode(65 + index) : `Bed-${index + 1}`;
    }

    function formatInr(val) {
        return Number(val || 0).toLocaleString('en-IN', { maximumFractionDigits: 2 });
    }

    function setBtnLoading(btn, isLoading, loadingText) {
        if (!btn) return;
        if (isLoading) {
            btn.dataset.originalHtml = btn.innerHTML;
            btn.disabled = true;
            btn.innerHTML = `<span class="spinner-border spinner-border-sm me-1" role="status"></span>${loadingText || 'Saving...'}`;
        } else {
            btn.disabled = false;
            if (btn.dataset.originalHtml) {
                btn.innerHTML = btn.dataset.originalHtml;
            }
        }
    }

    function showBoxError(el, message) {
        if (!el) return;
        if (!message) {
            el.classList.add('d-none');
            el.textContent = '';
            return;
        }
        el.textContent = message;
        el.classList.remove('d-none');
    }

    // =============================
    // Screen 1: Property & Amenities
    // =============================
    const propForm = document.getElementById('propertySetupForm');
    if (propForm) {
        const otherInput = document.getElementById('otherAmenityInput');
        const addOtherBtn = document.getElementById('addOtherAmenityBtn');
        const customList = document.getElementById('customAmenitiesList');
        const customErr = document.getElementById('customAmenityValidation');

        const existingCustomNames = () =>
            Array.from(customList.querySelectorAll('input[name="customAmenities"]'))
                .map((inp) => inp.value.trim().toLowerCase());

        const addCustomAmenityChip = () => {
            if (!otherInput || !customList) return;
            const raw = otherInput.value.trim();
            showBoxError(customErr, '');
            if (!raw) {
                showBoxError(customErr, 'Enter an amenity name before clicking Add.');
                otherInput.focus();
                return;
            }
            if (raw.length > 100) {
                showBoxError(customErr, 'Amenity name cannot exceed 100 characters.');
                return;
            }
            if (existingCustomNames().includes(raw.toLowerCase())) {
                showBoxError(customErr, `"${raw}" is already added.`);
                otherInput.focus();
                return;
            }

            const badge = document.createElement('span');
            badge.className = 'badge bg-primary-subtle text-primary border border-primary-subtle d-inline-flex align-items-center gap-2 py-2 px-3';
            badge.setAttribute('data-custom-chip', '');

            const textSpan = document.createElement('span');
            textSpan.textContent = raw;

            const hidden = document.createElement('input');
            hidden.type = 'hidden';
            hidden.name = 'customAmenities';
            hidden.value = raw;

            const closeBtn = document.createElement('button');
            closeBtn.type = 'button';
            closeBtn.className = 'btn-close';
            closeBtn.style.fontSize = '0.6rem';
            closeBtn.setAttribute('aria-label', `Remove ${raw}`);
            closeBtn.setAttribute('data-remove-custom-amenity', '');

            badge.appendChild(textSpan);
            badge.appendChild(hidden);
            badge.appendChild(closeBtn);
            customList.appendChild(badge);

            otherInput.value = '';
            otherInput.focus();
        };

        if (addOtherBtn) {
            addOtherBtn.addEventListener('click', addCustomAmenityChip);
        }

        if (otherInput) {
            otherInput.addEventListener('keydown', (e) => {
                if (e.key === 'Enter') {
                    e.preventDefault();
                    addCustomAmenityChip();
                }
            });
        }

        if (customList) {
            customList.addEventListener('click', (e) => {
                const btn = e.target.closest('[data-remove-custom-amenity]');
                if (!btn) return;
                const chip = btn.closest('[data-custom-chip]');
                if (chip) chip.remove();
            });
        }

        // --- Advanced Cashfree / Tax / House Rules toggle (self-contained vanilla JS) ---
        const advToggleBtn = document.getElementById('advancedPropToggleBtn');
        const advToggleIcon = document.getElementById('advancedPropToggleIcon');
        const advFieldsEl = document.getElementById('advancedPropFields');
        if (advToggleBtn && advFieldsEl) {
            const setAdvExpandedUi = (expanded) => {
                advFieldsEl.classList.toggle('d-none', !expanded);
                advFieldsEl.hidden = !expanded;
                advToggleBtn.setAttribute('aria-expanded', expanded ? 'true' : 'false');
                if (advToggleIcon) {
                    advToggleIcon.style.transform = expanded ? 'rotate(180deg)' : 'rotate(0deg)';
                }
            };
            // Ensure initial collapsed state matches aria-expanded
            setAdvExpandedUi(advToggleBtn.getAttribute('aria-expanded') === 'true');
            advToggleBtn.addEventListener('click', (ev) => {
                ev.preventDefault();
                ev.stopPropagation();
                const isCurrentlyOpen = !advFieldsEl.classList.contains('d-none') && !advFieldsEl.hidden;
                setAdvExpandedUi(!isCurrentlyOpen);
            });
        }

        // --- Google Maps Places Autocomplete / OpenStreetMap Nominatim + Leaflet Fallback ---
        const mapSearchInput = document.getElementById('propMapSearchInput');
        const mapClearBtn = document.getElementById('propClearMapSearchBtn');
        const mapSuggestionsEl = document.getElementById('propMapSuggestions');
        const mapPreviewEl = document.getElementById('propMapPreview');
        const addrInput = document.getElementById('propAddress');
        const cityInput = document.getElementById('propCity');
        const latInput = document.getElementById('propLatitude');
        const lngInput = document.getElementById('propLongitude');
        const gmapsKey = (propForm.getAttribute('data-google-maps-key') || '').trim();
        let osmMap = null;
        let osmMarker = null;
        let googleMap = null;
        let googleMarker = null;

        const updateMapPreview = (lat, lng, label) => {
            if (!mapPreviewEl || !Number.isFinite(lat) || !Number.isFinite(lng)) return;
            mapPreviewEl.classList.remove('d-none');

            if (gmapsKey && window.google && window.google.maps) {
                const pos = { lat, lng };
                if (!googleMap) {
                    googleMap = new window.google.maps.Map(mapPreviewEl, { center: pos, zoom: 15, streetViewControl: false, mapTypeControl: false });
                    googleMarker = new window.google.maps.Marker({ position: pos, map: googleMap, title: label || 'PG Location' });
                } else {
                    googleMap.setCenter(pos);
                    googleMarker.setPosition(pos);
                }
                return;
            }

            if (window.L) {
                if (!osmMap) {
                    osmMap = window.L.map(mapPreviewEl).setView([lat, lng], 15);
                    window.L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
                        maxZoom: 19,
                        attribution: '&copy; OpenStreetMap'
                    }).addTo(osmMap);
                    osmMarker = window.L.marker([lat, lng]).addTo(osmMap);
                } else {
                    osmMap.setView([lat, lng], 15);
                    if (osmMarker) osmMarker.setLatLng([lat, lng]);
                }
                setTimeout(() => osmMap && osmMap.invalidateSize(), 150);
            }
        };

        const applyPickedLocation = ({ address, city, lat, lng }) => {
            if (addrInput && address) addrInput.value = address.slice(0, 300);
            if (cityInput && city) cityInput.value = city.slice(0, 100);
            if (latInput && Number.isFinite(lat)) latInput.value = lat.toFixed(6);
            if (lngInput && Number.isFinite(lng)) lngInput.value = lng.toFixed(6);
            if (mapSuggestionsEl) {
                mapSuggestionsEl.classList.add('d-none');
                mapSuggestionsEl.innerHTML = '';
            }
            if (Number.isFinite(lat) && Number.isFinite(lng)) {
                updateMapPreview(lat, lng, address);
            }
        };

        if (mapClearBtn && mapSearchInput) {
            mapClearBtn.addEventListener('click', () => {
                mapSearchInput.value = '';
                if (mapSuggestionsEl) {
                    mapSuggestionsEl.classList.add('d-none');
                    mapSuggestionsEl.innerHTML = '';
                }
            });
        }

        if (latInput && lngInput) {
            const initLat = parseFloat(latInput.value);
            const initLng = parseFloat(lngInput.value);
            if (Number.isFinite(initLat) && Number.isFinite(initLng)) {
                setTimeout(() => updateMapPreview(initLat, initLng, addrInput?.value || ''), 300);
            }
            const onManualCoordChange = () => {
                const lt = parseFloat(latInput.value);
                const lg = parseFloat(lngInput.value);
                if (Number.isFinite(lt) && Number.isFinite(lg)) {
                    updateMapPreview(lt, lg, addrInput?.value || '');
                }
            };
            latInput.addEventListener('change', onManualCoordChange);
            lngInput.addEventListener('change', onManualCoordChange);
        }

        if (mapSearchInput) {
            const initGooglePlaces = () => {
                if (!(window.google && window.google.maps && window.google.maps.places)) return false;
                const autocomplete = new window.google.maps.places.Autocomplete(mapSearchInput, {
                    fields: ['formatted_address', 'address_components', 'geometry', 'name']
                });
                autocomplete.addListener('place_changed', () => {
                    const place = autocomplete.getPlace();
                    if (!place || !place.geometry || !place.geometry.location) return;
                    const comps = place.address_components || [];
                    const cityComp = comps.find((c) => c.types.includes('locality'))
                        || comps.find((c) => c.types.includes('administrative_area_level_2'))
                        || comps.find((c) => c.types.includes('sublocality_level_1'));
                    applyPickedLocation({
                        address: place.formatted_address || place.name || '',
                        city: cityComp ? cityComp.long_name : '',
                        lat: place.geometry.location.lat(),
                        lng: place.geometry.location.lng()
                    });
                });
                return true;
            };

            if (gmapsKey) {
                let tries = 0;
                const poll = setInterval(() => {
                    tries += 1;
                    if (initGooglePlaces() || tries >= 25) clearInterval(poll);
                }, 250);
            } else if (mapSuggestionsEl) {
                let debounceTimer = null;
                mapSearchInput.addEventListener('input', () => {
                    const q = mapSearchInput.value.trim();
                    clearTimeout(debounceTimer);
                    if (q.length < 3) {
                        mapSuggestionsEl.classList.add('d-none');
                        mapSuggestionsEl.innerHTML = '';
                        return;
                    }
                    debounceTimer = setTimeout(async () => {
                        try {
                            const url = `https://nominatim.openstreetmap.org/search?format=json&addressdetails=1&limit=5&countrycodes=in&q=${encodeURIComponent(q)}`;
                            const resp = await fetch(url, { headers: { Accept: 'application/json' } });
                            if (!resp.ok) return;
                            const items = await resp.json();
                            if (!Array.isArray(items) || items.length === 0) {
                                mapSuggestionsEl.innerHTML = '<div class="list-group-item small text-muted">No matching addresses found.</div>';
                                mapSuggestionsEl.classList.remove('d-none');
                                return;
                            }
                            mapSuggestionsEl.innerHTML = '';
                            items.forEach((item) => {
                                const btn = document.createElement('button');
                                btn.type = 'button';
                                btn.className = 'list-group-item list-group-item-action small py-2 text-start';
                                btn.textContent = item.display_name || '';
                                btn.addEventListener('click', () => {
                                    const addrObj = item.address || {};
                                    const city = addrObj.city || addrObj.town || addrObj.village || addrObj.county || addrObj.state_district || '';
                                    mapSearchInput.value = item.display_name || '';
                                    applyPickedLocation({
                                        address: item.display_name || '',
                                        city,
                                        lat: parseFloat(item.lat),
                                        lng: parseFloat(item.lon)
                                    });
                                });
                                mapSuggestionsEl.appendChild(btn);
                            });
                            mapSuggestionsEl.classList.remove('d-none');
                        } catch {
                            mapSuggestionsEl.classList.add('d-none');
                        }
                    }, 350);
                });

                document.addEventListener('click', (ev) => {
                    if (!mapSearchInput.contains(ev.target) && !mapSuggestionsEl.contains(ev.target)) {
                        mapSuggestionsEl.classList.add('d-none');
                    }
                });
            }
        }

        // --- Property Photos Upload (Max 10 Images) ---
        const photosInput = document.getElementById('propPhotosInput');
        const photosGrid = document.getElementById('propPhotosPreviewGrid');
        const photosBadge = document.getElementById('propPhotosCountBadge');
        const photosError = document.getElementById('propPhotosError');
        const newPhotosHidden = document.getElementById('propNewPhotosJson');
        const MAX_PROP_PHOTOS = 10;
        const MAX_PHOTO_BYTES = 5 * 1024 * 1024;
        const ALLOWED_PHOTO_TYPES = new Set(['image/png', 'image/jpeg', 'image/webp']);
        let queuedPhotos = []; // [{ base64DataUrl, fileName }]

        const getExistingPhotoCount = () =>
            photosGrid ? photosGrid.querySelectorAll('[data-existing-photo-card]').length : 0;

        const syncPhotosUi = () => {
            const total = getExistingPhotoCount() + queuedPhotos.length;
            if (photosBadge) {
                photosBadge.textContent = `${total} / ${MAX_PROP_PHOTOS}`;
                photosBadge.classList.toggle('bg-warning-subtle', total >= MAX_PROP_PHOTOS);
                photosBadge.classList.toggle('bg-secondary-subtle', total < MAX_PROP_PHOTOS);
            }
            if (newPhotosHidden) {
                newPhotosHidden.value = queuedPhotos.length > 0 ? JSON.stringify(queuedPhotos) : '';
            }
        };

        const renderNewPhotoCard = (photoObj, idx) => {
            if (!photosGrid) return;
            const col = document.createElement('div');
            col.className = 'col-4 col-sm-3 col-md-2';
            col.setAttribute('data-new-photo-idx', String(idx));

            const box = document.createElement('div');
            box.className = 'position-relative rounded-3 overflow-hidden border';
            box.style.aspectRatio = '4/3';
            box.style.background = 'var(--bg-subtle)';

            const img = document.createElement('img');
            img.src = photoObj.base64DataUrl;
            img.alt = photoObj.fileName || 'New photo';
            img.className = 'w-100 h-100';
            img.style.objectFit = 'cover';

            const rmBtn = document.createElement('button');
            rmBtn.type = 'button';
            rmBtn.className = 'btn btn-danger btn-sm position-absolute top-0 end-0 m-1 p-0 d-flex align-items-center justify-content-center';
            rmBtn.style.width = '22px';
            rmBtn.style.height = '22px';
            rmBtn.style.lineHeight = '1';
            rmBtn.setAttribute('aria-label', 'Remove photo');
            rmBtn.innerHTML = '<i class="bi bi-x" style="font-size: 0.9rem;"></i>';
            rmBtn.addEventListener('click', () => {
                queuedPhotos = queuedPhotos.filter((p) => p !== photoObj);
                col.remove();
                syncPhotosUi();
            });

            box.appendChild(img);
            box.appendChild(rmBtn);
            if (getExistingPhotoCount() === 0 && idx === 0 && !photosGrid.querySelector('[data-cover-badge]')) {
                const badge = document.createElement('span');
                badge.className = 'badge bg-primary position-absolute bottom-0 start-0 m-1';
                badge.style.fontSize = '0.62rem';
                badge.setAttribute('data-cover-badge', '');
                badge.textContent = 'Cover';
                box.appendChild(badge);
            }
            col.appendChild(box);
            photosGrid.appendChild(col);
        };

        if (photosGrid) {
            photosGrid.addEventListener('click', (ev) => {
                const btn = ev.target.closest('[data-remove-existing-photo]');
                if (!btn) return;
                const card = btn.closest('[data-existing-photo-card]');
                if (card) {
                    card.remove();
                    showBoxError(photosError, '');
                    syncPhotosUi();
                }
            });
        }

        const readFileAsDataUrl = (file) => new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(String(reader.result || ''));
            reader.onerror = () => reject(new Error(`Failed to read ${file.name}`));
            reader.readAsDataURL(file);
        });

        if (photosInput && photosGrid) {
            photosInput.addEventListener('change', async () => {
                showBoxError(photosError, '');
                const files = Array.from(photosInput.files || []);
                photosInput.value = '';
                if (files.length === 0) return;

                const availableSlots = MAX_PROP_PHOTOS - (getExistingPhotoCount() + queuedPhotos.length);
                if (availableSlots <= 0) {
                    showBoxError(photosError, `Maximum ${MAX_PROP_PHOTOS} photos allowed per property. Remove a photo first.`);
                    return;
                }

                const errors = [];
                const toProcess = files.slice(0, availableSlots);
                if (files.length > availableSlots) {
                    errors.push(`Only the first ${availableSlots} photo(s) were added (max ${MAX_PROP_PHOTOS} total).`);
                }

                for (const file of toProcess) {
                    if (!ALLOWED_PHOTO_TYPES.has(file.type)) {
                        errors.push(`${file.name}: only PNG, JPEG, or WebP allowed.`);
                        continue;
                    }
                    if (file.size > MAX_PHOTO_BYTES) {
                        errors.push(`${file.name}: exceeds 5 MB limit.`);
                        continue;
                    }
                    try {
                        const dataUrl = await readFileAsDataUrl(file);
                        const photoObj = { base64DataUrl: dataUrl, fileName: file.name };
                        const idx = queuedPhotos.length;
                        queuedPhotos.push(photoObj);
                        renderNewPhotoCard(photoObj, idx);
                    } catch {
                        errors.push(`${file.name}: could not be read.`);
                    }
                }

                syncPhotosUi();
                if (errors.length > 0) {
                    showBoxError(photosError, errors.join(' '));
                }
            });
        }

        propForm.addEventListener('submit', (e) => {
            syncPhotosUi();
            if (!propForm.checkValidity()) {
                e.preventDefault();
                e.stopPropagation();
                propForm.classList.add('was-validated');
                return;
            }
            propForm.classList.add('was-validated');
            const clickedBtn = document.activeElement && document.activeElement.matches('[data-submit-btn]')
                ? document.activeElement
                : propForm.querySelector('[data-submit-btn]');
            if (clickedBtn) {
                setBtnLoading(clickedBtn, true, 'Saving...');
            }
        });
    }

    // =============================
    // Screen 2: Floors, Rooms & Halls
    // =============================
    const layoutRoot = document.getElementById('propertyLayoutApp');
    if (!layoutRoot) return;

    const propertyId = Number(layoutRoot.getAttribute('data-property-id'));
    const initialEl = document.getElementById('propertyLayoutInitialData');
    let state = {
        layout: initialEl ? JSON.parse(initialEl.textContent) : null,
        activeFloorId: null,
        pendingDeleteAction: null
    };

    if (state.layout && Array.isArray(state.layout.floors) && state.layout.floors.length > 0) {
        state.activeFloorId = state.layout.floors[0].id;
    }

    // DOM elements
    const summaryFloorCount = document.getElementById('summaryFloorCount');
    const summaryUnitCount = document.getElementById('summaryUnitCount');
    const summaryBedCount = document.getElementById('summaryBedCount');
    const layoutErrorBanner = document.getElementById('layoutErrorBanner');
    const layoutErrorText = document.getElementById('layoutErrorText');
    const layoutLoadingBanner = document.getElementById('layoutLoadingBanner');
    const dismissLayoutErrorBtn = document.getElementById('dismissLayoutErrorBtn');

    const floorTabsContainer = document.getElementById('floorTabsContainer');
    const activeFloorActions = document.getElementById('activeFloorActions');
    const floorEmptyState = document.getElementById('floorEmptyState');
    const unitsGridContainer = document.getElementById('unitsGridContainer');

    const openBulkAddBtn = document.getElementById('openBulkAddBtn');
    const openCopyFloorBtn = document.getElementById('openCopyFloorBtn');
    const openAddFloorBtn = document.getElementById('openAddFloorBtn');
    const emptyAddFloorBtn = document.getElementById('emptyAddFloorBtn');
    const renameFloorBtn = document.getElementById('renameFloorBtn');
    const deleteFloorBtn = document.getElementById('deleteFloorBtn');

    // Unit Editor Drawer
    const unitDrawerEl = document.getElementById('unitEditorDrawer');
    const unitDrawer = unitDrawerEl && window.bootstrap ? new window.bootstrap.Offcanvas(unitDrawerEl) : null;
    const unitEditorForm = document.getElementById('unitEditorForm');
    const unitEditorId = document.getElementById('unitEditorId');
    const unitEditorFloorId = document.getElementById('unitEditorFloorId');
    const unitEditorTitle = document.getElementById('unitEditorTitle');
    const unitEditorFloorSub = document.getElementById('unitEditorFloorSub');
    const unitDrawerError = document.getElementById('unitDrawerError');
    const unitTypeInput = document.getElementById('unitTypeInput');
    const unitTypeBtns = document.querySelectorAll('[data-unit-type-btn]');
    const unitNameLabel = document.getElementById('unitNameLabel');
    const unitNameInput = document.getElementById('unitNameInput');
    const unitHasBedsCheck = document.getElementById('unitHasBedsCheck');
    const unitBedsConfigSection = document.getElementById('unitBedsConfigSection');
    const unitBedCountInput = document.getElementById('unitBedCountInput');
    const bedStepperMinus = document.getElementById('bedStepperMinus');
    const bedStepperPlus = document.getElementById('bedStepperPlus');
    const unitSharingPreview = document.getElementById('unitSharingPreview');
    const unitDefaultRentInput = document.getElementById('unitDefaultRentInput');
    const toggleBedOverridesBtn = document.getElementById('toggleBedOverridesBtn');
    const bedOverridesContainer = document.getElementById('bedOverridesContainer');
    const unitIsAcCheck = document.getElementById('unitIsAcCheck');
    const unitAttachedBathCheck = document.getElementById('unitAttachedBathCheck');
    const unitCommonBathCheck = document.getElementById('unitCommonBathCheck');
    const unitHasBalconyCheck = document.getElementById('unitHasBalconyCheck');
    const unitHasAcMeterCheck = document.getElementById('unitHasAcMeterCheck');
    const unitAcMeterReadingWrap = document.getElementById('unitAcMeterReadingWrap');
    const unitLastAcMeterReadingInput = document.getElementById('unitLastAcMeterReadingInput');
    const bulkHasAcMeterCheck = document.getElementById('bulkHasAcMeterCheck');
    if (unitHasAcMeterCheck && unitAcMeterReadingWrap) {
        unitHasAcMeterCheck.addEventListener('change', () => {
            unitAcMeterReadingWrap.classList.toggle('d-none', !unitHasAcMeterCheck.checked);
        });
    }
    const saveUnitBtn = document.getElementById('saveUnitBtn');
    const duplicateUnitBtn = document.getElementById('duplicateUnitBtn');
    const deleteUnitBtn = document.getElementById('deleteUnitBtn');

    // Modals
    const floorModalEl = document.getElementById('floorModal');
    const floorModal = floorModalEl && window.bootstrap ? new window.bootstrap.Modal(floorModalEl) : null;
    const floorModalForm = document.getElementById('floorModalForm');
    const floorModalEditId = document.getElementById('floorModalEditId');
    const floorModalTitle = document.getElementById('floorModalTitle');
    const floorLevelInput = document.getElementById('floorLevelInput');
    const floorLabelInput = document.getElementById('floorLabelInput');
    const floorModalError = document.getElementById('floorModalError');
    const floorModalSubmitBtn = document.getElementById('floorModalSubmitBtn');

    const copyFloorModalEl = document.getElementById('copyFloorModal');
    const copyFloorModal = copyFloorModalEl && window.bootstrap ? new window.bootstrap.Modal(copyFloorModalEl) : null;
    const copyFloorModalForm = document.getElementById('copyFloorModalForm');
    const copyFloorError = document.getElementById('copyFloorError');
    const copyFloorSourceSummary = document.getElementById('copyFloorSourceSummary');
    const copyTargetLevelInput = document.getElementById('copyTargetLevelInput');
    const copyTargetLabelInput = document.getElementById('copyTargetLabelInput');
    const copyFloorSubmitBtn = document.getElementById('copyFloorSubmitBtn');

    const bulkAddModalEl = document.getElementById('bulkAddModal');
    const bulkAddModal = bulkAddModalEl && window.bootstrap ? new window.bootstrap.Modal(bulkAddModalEl) : null;
    const bulkAddForm = document.getElementById('bulkAddForm');
    const bulkAddError = document.getElementById('bulkAddError');
    const bulkPrefixInput = document.getElementById('bulkPrefixInput');
    const bulkStartInput = document.getElementById('bulkStartInput');
    const bulkEndInput = document.getElementById('bulkEndInput');
    const bulkNamesPreview = document.getElementById('bulkNamesPreview');
    const bulkBedCountInput = document.getElementById('bulkBedCountInput');
    const bulkSharingPreview = document.getElementById('bulkSharingPreview');
    const bulkRentInput = document.getElementById('bulkRentInput');
    const bulkAcCheck = document.getElementById('bulkAcCheck');
    const bulkBathCheck = document.getElementById('bulkBathCheck');
    const bulkCommonBathCheck = document.getElementById('bulkCommonBathCheck');
    const bulkBalconyCheck = document.getElementById('bulkBalconyCheck');
    const bulkAddSubmitBtn = document.getElementById('bulkAddSubmitBtn');

    function bindMutuallyExclusiveBath(attachedEl, commonEl) {
        if (!attachedEl || !commonEl) return;
        attachedEl.addEventListener('change', () => {
            if (attachedEl.checked) commonEl.checked = false;
        });
        commonEl.addEventListener('change', () => {
            if (commonEl.checked) attachedEl.checked = false;
        });
    }
    bindMutuallyExclusiveBath(unitAttachedBathCheck, unitCommonBathCheck);
    bindMutuallyExclusiveBath(bulkBathCheck, bulkCommonBathCheck);

    const confirmDeleteModalEl = document.getElementById('confirmDeleteModal');
    const confirmDeleteModal = confirmDeleteModalEl && window.bootstrap ? new window.bootstrap.Modal(confirmDeleteModalEl) : null;
    const confirmDeleteMessage = document.getElementById('confirmDeleteMessage');
    const confirmDeleteActionBtn = document.getElementById('confirmDeleteActionBtn');

    let currentEditingUnit = null;
    let floorLabelAutoMode = true;

    async function apiRequest(url, options) {
        const res = await fetch(url, {
            headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
            ...options
        });
        let payload = null;
        if (res.status !== 204) {
            try {
                payload = await res.json();
            } catch {
                payload = null;
            }
        }
        if (!res.ok) {
            const msg = payload?.message || `Request failed (${res.status})`;
            throw new Error(msg);
        }
        return payload;
    }

    function setGlobalLoading(loading) {
        if (!layoutLoadingBanner) return;
        layoutLoadingBanner.classList.toggle('d-none', !loading);
        layoutLoadingBanner.classList.toggle('d-flex', loading);
    }

    function setGlobalError(msg) {
        if (!layoutErrorBanner || !layoutErrorText) return;
        if (!msg) {
            layoutErrorBanner.classList.add('d-none');
            layoutErrorBanner.classList.remove('d-flex');
            layoutErrorText.textContent = '';
            return;
        }
        layoutErrorText.textContent = msg;
        layoutErrorBanner.classList.remove('d-none');
        layoutErrorBanner.classList.add('d-flex');
    }

    if (dismissLayoutErrorBtn) {
        dismissLayoutErrorBtn.addEventListener('click', () => setGlobalError(''));
    }

    async function refreshLayout(preferredFloorId) {
        setGlobalLoading(true);
        setGlobalError('');
        try {
            const fresh = await apiRequest(`/ops/setup/properties/${propertyId}/layout`, { method: 'GET' });
            state.layout = fresh;
            if (preferredFloorId && fresh.floors.some((f) => f.id === preferredFloorId)) {
                state.activeFloorId = preferredFloorId;
            } else if (!fresh.floors.some((f) => f.id === state.activeFloorId)) {
                state.activeFloorId = fresh.floors.length > 0 ? fresh.floors[0].id : null;
            }
            renderLayout();
        } catch (err) {
            setGlobalError(err.message || 'Failed to load property layout.');
        } finally {
            setGlobalLoading(false);
        }
    }

    function getActiveFloor() {
        if (!state.layout || !Array.isArray(state.layout.floors)) return null;
        return state.layout.floors.find((f) => f.id === state.activeFloorId) || null;
    }

    function renderLayout() {
        if (!state.layout) return;
        const floors = state.layout.floors || [];
        summaryFloorCount.textContent = String(state.layout.floorCount ?? floors.length);
        summaryUnitCount.textContent = String(state.layout.unitCount ?? 0);
        summaryBedCount.textContent = String(state.layout.totalBeds ?? 0);

        const hasFloors = floors.length > 0;
        openBulkAddBtn.disabled = !hasFloors;
        openCopyFloorBtn.disabled = !hasFloors;
        floorEmptyState.classList.toggle('d-none', hasFloors);

        // Render floor tabs
        floorTabsContainer.innerHTML = '';
        floors.forEach((f) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = `pgms-floor-tab ${f.id === state.activeFloorId ? 'active' : ''}`;
            btn.setAttribute('role', 'tab');
            btn.setAttribute('aria-selected', f.id === state.activeFloorId ? 'true' : 'false');

            const labelSpan = document.createElement('span');
            labelSpan.textContent = f.label;
            const countBadge = document.createElement('span');
            countBadge.className = 'badge rounded-pill bg-secondary-subtle text-body';
            countBadge.textContent = `${f.unitCount}`;

            btn.appendChild(labelSpan);
            btn.appendChild(countBadge);
            btn.addEventListener('click', () => {
                state.activeFloorId = f.id;
                renderLayout();
            });
            floorTabsContainer.appendChild(btn);
        });

        const activeFloor = getActiveFloor();
        activeFloorActions.classList.toggle('d-none', !activeFloor);
        unitsGridContainer.innerHTML = '';

        if (!activeFloor) return;

        // Render unit cards
        (activeFloor.units || []).forEach((unit) => {
            const col = document.createElement('div');
            col.className = 'col-12 col-md-6 col-xl-4';

            const card = document.createElement('div');
            card.className = 'pgms-unit-card';
            card.setAttribute('role', 'button');
            card.setAttribute('tabindex', '0');

            // Top row: unit name, Room/Hall badge, sharing label
            const topDiv = document.createElement('div');
            const headerRow = document.createElement('div');
            headerRow.className = 'd-flex justify-content-between align-items-start gap-2 mb-2';

            const titleWrap = document.createElement('div');
            const titleEl = document.createElement('div');
            titleEl.className = 'fw-bold fs-6 d-flex align-items-center gap-2';
            const nameText = document.createElement('span');
            nameText.textContent = unit.type === 'Hall' ? unit.name : `Room ${String(unit.name || '').replace(/^room\s+/i, '')}`;
            const typeBadge = document.createElement('span');
            typeBadge.className = unit.type === 'Hall'
                ? 'badge bg-info-subtle text-info-emphasis'
                : 'badge bg-primary-subtle text-primary';
            typeBadge.textContent = unit.type;
            titleEl.appendChild(nameText);
            titleEl.appendChild(typeBadge);

            const sharingEl = document.createElement('div');
            sharingEl.className = 'small text-muted mt-1';
            sharingEl.textContent = unit.hasBeds
                ? `${unit.sharingLabel} (${unit.bedCount} bed${unit.bedCount === 1 ? '' : 's'})`
                : 'Common Area (No beds)';

            titleWrap.appendChild(titleEl);
            titleWrap.appendChild(sharingEl);

            const rentWrap = document.createElement('div');
            rentWrap.className = 'text-end small';
            if (unit.hasBeds && unit.minRent != null) {
                const rentVal = document.createElement('div');
                rentVal.className = 'fw-bold text-primary';
                rentVal.textContent = unit.minRent === unit.maxRent
                    ? `₹${formatInr(unit.minRent)}/bed`
                    : `₹${formatInr(unit.minRent)}–₹${formatInr(unit.maxRent)}`;
                rentWrap.appendChild(rentVal);
            } else {
                const noRent = document.createElement('div');
                noRent.className = 'text-muted';
                noRent.textContent = 'Non-rentable';
                rentWrap.appendChild(noRent);
            }

            headerRow.appendChild(titleWrap);
            headerRow.appendChild(rentWrap);
            topDiv.appendChild(headerRow);

            // Facilities badges
            const facRow = document.createElement('div');
            facRow.className = 'd-flex flex-wrap gap-1 mb-3';
            if (unit.isAc) {
                const b = document.createElement('span');
                b.className = 'badge bg-secondary-subtle text-body border';
                b.textContent = 'AC';
                facRow.appendChild(b);
            }
            if (unit.hasAttachedBathroom) {
                const b = document.createElement('span');
                b.className = 'badge bg-secondary-subtle text-body border';
                b.textContent = 'Attached Bath';
                facRow.appendChild(b);
            } else if (unit.hasCommonBathroom) {
                const b = document.createElement('span');
                b.className = 'badge bg-secondary-subtle text-body border';
                b.textContent = 'Common Bath';
                facRow.appendChild(b);
            }
            if (unit.hasBalcony) {
                const b = document.createElement('span');
                b.className = 'badge bg-secondary-subtle text-body border';
                b.textContent = 'Balcony';
                facRow.appendChild(b);
            }
            if (!unit.isAc && !unit.hasAttachedBathroom && !unit.hasCommonBathroom && !unit.hasBalcony) {
                const b = document.createElement('span');
                b.className = 'badge bg-secondary-subtle text-muted border';
                b.textContent = 'Standard';
                facRow.appendChild(b);
            }
            topDiv.appendChild(facRow);

            // Bed chips
            const bedsWrap = document.createElement('div');
            bedsWrap.className = 'd-flex flex-wrap gap-1 mb-3';
            if (unit.hasBeds && Array.isArray(unit.beds) && unit.beds.length > 0) {
                unit.beds.forEach((bed) => {
                    const chip = document.createElement('span');
                    chip.className = `pgms-bed-chip pgms-bed-chip-${bed.status}`;
                    chip.title = `Bed ${bed.bedLabel} · ${bed.status} · ₹${formatInr(bed.monthlyRent)}/mo${bed.occupantName ? ` (${bed.occupantName})` : ''}`;
                    chip.textContent = `${bed.bedLabel} · ₹${formatInr(bed.monthlyRent)}`;
                    bedsWrap.appendChild(chip);
                });
            } else {
                const commonNote = document.createElement('span');
                commonNote.className = 'small text-muted fst-italic';
                commonNote.textContent = 'Shared facility / common space';
                bedsWrap.appendChild(commonNote);
            }

            const footerRow = document.createElement('div');
            footerRow.className = 'pt-2 border-top d-flex justify-content-between align-items-center small text-muted';
            const editHint = document.createElement('span');
            editHint.textContent = 'Click to edit or manage beds';
            const icon = document.createElement('i');
            icon.className = 'bi bi-sliders';
            footerRow.appendChild(editHint);
            footerRow.appendChild(icon);

            card.appendChild(topDiv);
            card.appendChild(bedsWrap);
            card.appendChild(footerRow);

            card.addEventListener('click', () => openUnitEditor(activeFloor, unit));
            card.addEventListener('keydown', (e) => {
                if (e.key === 'Enter' || e.key === ' ') {
                    e.preventDefault();
                    openUnitEditor(activeFloor, unit);
                }
            });

            col.appendChild(card);
            unitsGridContainer.appendChild(col);
        });

        // + Add Room card
        unitsGridContainer.appendChild(createActionCard('Add Room', 'bi-door-open', 'Single, Double, or up to 20 beds', () => {
            openUnitEditor(activeFloor, null, 'Room');
        }));

        // + Add Hall card
        unitsGridContainer.appendChild(createActionCard('Add Hall', 'bi-columns-gap', 'Dormitory with beds or Common Area', () => {
            openUnitEditor(activeFloor, null, 'Hall');
        }));
    }

    function createActionCard(title, iconClass, subtitle, onClick) {
        const col = document.createElement('div');
        col.className = 'col-12 col-md-6 col-xl-4';

        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'pgms-add-unit-card w-100';

        const icon = document.createElement('i');
        icon.className = `bi ${iconClass} fs-3`;
        const titleEl = document.createElement('div');
        titleEl.className = 'fw-bold';
        titleEl.textContent = `+ ${title}`;
        const subEl = document.createElement('div');
        subEl.className = 'small text-muted';
        subEl.textContent = subtitle;

        btn.appendChild(icon);
        btn.appendChild(titleEl);
        btn.appendChild(subEl);
        btn.addEventListener('click', onClick);
        col.appendChild(btn);
        return col;
    }

    // =============================
    // Unit Side Panel / Bottom Sheet
    // =============================
    function setUnitType(type) {
        unitTypeInput.value = type;
        unitTypeBtns.forEach((btn) => {
            btn.classList.toggle('active', btn.getAttribute('data-unit-type-btn') === type);
        });
        unitNameLabel.innerHTML = type === 'Hall'
            ? 'Hall Name <span class="text-danger">*</span>'
            : 'Room Number / Name <span class="text-danger">*</span>';
        unitNameInput.placeholder = type === 'Hall' ? 'e.g. Dining Hall or Dorm-A' : 'e.g. 101';
    }

    unitTypeBtns.forEach((btn) => {
        btn.addEventListener('click', () => {
            const type = btn.getAttribute('data-unit-type-btn');
            setUnitType(type);
        });
    });

    function syncBedsVisibilityAndPreview() {
        const hasBeds = unitHasBedsCheck.checked;
        unitBedsConfigSection.classList.toggle('d-none', !hasBeds);
        unitBedCountInput.disabled = !hasBeds;
        unitDefaultRentInput.disabled = !hasBeds;
        unitDefaultRentInput.required = hasBeds;

        let count = parseInt(unitBedCountInput.value, 10);
        if (isNaN(count) || count < 1) count = 1;
        if (count > 20) count = 20;
        if (hasBeds) {
            unitBedCountInput.value = String(count);
        }

        unitSharingPreview.textContent = deriveSharingLabel(hasBeds, hasBeds ? count : 0);
        renderBedOverrides();
    }

    function renderBedOverrides() {
        if (!bedOverridesContainer) return;
        const hasBeds = unitHasBedsCheck.checked;
        if (!hasBeds) {
            bedOverridesContainer.innerHTML = '';
            return;
        }

        const count = Math.max(1, Math.min(20, parseInt(unitBedCountInput.value, 10) || 1));
        const existingValues = {};
        bedOverridesContainer.querySelectorAll('input[data-bed-label]').forEach((inp) => {
            existingValues[inp.getAttribute('data-bed-label')] = inp.value;
        });

        const existingBeds = currentEditingUnit && Array.isArray(currentEditingUnit.beds)
            ? currentEditingUnit.beds
            : [];
        const defaultRentVal = unitDefaultRentInput.value;

        bedOverridesContainer.innerHTML = '';
        for (let i = 0; i < count; i++) {
            const existingBed = existingBeds[i] || null;
            const label = existingBed ? existingBed.bedLabel : defaultBedLabel(i);
            const row = document.createElement('div');
            row.className = 'd-flex align-items-center justify-content-between gap-2';

            const left = document.createElement('div');
            left.className = 'd-flex align-items-center gap-2 small';
            const lblSpan = document.createElement('span');
            lblSpan.className = 'fw-semibold';
            lblSpan.textContent = `Bed ${label}`;
            left.appendChild(lblSpan);

            if (existingBed && existingBed.status !== 'Vacant') {
                const statusBadge = document.createElement('span');
                statusBadge.className = `status-pill pill-${existingBed.status}`;
                statusBadge.textContent = existingBed.status;
                left.appendChild(statusBadge);
            }

            const input = document.createElement('input');
            input.type = 'number';
            input.step = '0.01';
            input.min = '0.01';
            input.className = 'form-control form-control-sm';
            input.style.maxWidth = '140px';
            input.placeholder = defaultRentVal ? `Default: ${defaultRentVal}` : 'Rent (₹)';
            input.setAttribute('data-bed-label', label);

            if (existingValues[label] !== undefined) {
                input.value = existingValues[label];
            } else if (existingBed && existingBed.monthlyRent != null) {
                input.value = String(existingBed.monthlyRent);
            }

            row.appendChild(left);
            row.appendChild(input);
            bedOverridesContainer.appendChild(row);
        }
    }

    unitHasBedsCheck.addEventListener('change', syncBedsVisibilityAndPreview);
    unitBedCountInput.addEventListener('input', syncBedsVisibilityAndPreview);
    unitDefaultRentInput.addEventListener('input', () => {
        if (!bedOverridesContainer.classList.contains('d-none')) {
            bedOverridesContainer.querySelectorAll('input[data-bed-label]').forEach((inp) => {
                inp.placeholder = unitDefaultRentInput.value ? `Default: ${unitDefaultRentInput.value}` : 'Rent (₹)';
            });
        }
    });

    bedStepperMinus.addEventListener('click', () => {
        const cur = parseInt(unitBedCountInput.value, 10) || 1;
        unitBedCountInput.value = String(Math.max(1, cur - 1));
        syncBedsVisibilityAndPreview();
    });

    bedStepperPlus.addEventListener('click', () => {
        const cur = parseInt(unitBedCountInput.value, 10) || 1;
        unitBedCountInput.value = String(Math.min(20, cur + 1));
        syncBedsVisibilityAndPreview();
    });

    toggleBedOverridesBtn.addEventListener('click', () => {
        const isHidden = bedOverridesContainer.classList.contains('d-none');
        bedOverridesContainer.classList.toggle('d-none', !isHidden);
        toggleBedOverridesBtn.textContent = isHidden ? 'Hide per-bed rents' : 'Customize per bed';
        if (isHidden) {
            renderBedOverrides();
        }
    });

    function openUnitEditor(floor, unit, defaultType) {
        currentEditingUnit = unit || null;
        showBoxError(unitDrawerError, '');
        unitEditorForm.classList.remove('was-validated');
        unitEditorFloorId.value = String(floor.id);
        unitEditorFloorSub.textContent = `${floor.label} (Level ${floor.level})`;

        bedOverridesContainer.innerHTML = '';
        bedOverridesContainer.classList.add('d-none');
        toggleBedOverridesBtn.textContent = 'Customize per bed';

        if (unit) {
            unitEditorId.value = String(unit.id);
            unitEditorTitle.textContent = `Edit ${unit.type}: ${unit.name}`;
            setUnitType(unit.type);
            unitNameInput.value = unit.name;
            unitHasBedsCheck.checked = !!unit.hasBeds;
            unitBedCountInput.value = String(unit.hasBeds ? Math.max(1, unit.bedCount) : 2);
            unitDefaultRentInput.value = unit.minRent != null ? String(unit.minRent) : '9500';
            unitIsAcCheck.checked = !!unit.isAc;
            unitAttachedBathCheck.checked = !!unit.hasAttachedBathroom;
            if (unitCommonBathCheck) {
                unitCommonBathCheck.checked = !unit.hasAttachedBathroom && !!unit.hasCommonBathroom;
            }
            unitHasBalconyCheck.checked = !!unit.hasBalcony;
            if (unitHasAcMeterCheck) unitHasAcMeterCheck.checked = !!unit.hasAcMeter;
            if (unitLastAcMeterReadingInput) unitLastAcMeterReadingInput.value = String(unit.lastAcMeterReading ?? 0);
            if (unitAcMeterReadingWrap) unitAcMeterReadingWrap.classList.toggle('d-none', !unit.hasAcMeter);

            duplicateUnitBtn.classList.remove('d-none');
            deleteUnitBtn.classList.remove('d-none');

            // If beds have mixed rents, auto-expand overrides
            if (unit.hasBeds && unit.minRent !== unit.maxRent) {
                bedOverridesContainer.classList.remove('d-none');
                toggleBedOverridesBtn.textContent = 'Hide per-bed rents';
            }
        } else {
            const type = defaultType || 'Room';
            unitEditorId.value = '';
            unitEditorTitle.textContent = `Add ${type}`;
            setUnitType(type);
            unitNameInput.value = '';
            unitHasBedsCheck.checked = true;
            unitBedCountInput.value = type === 'Hall' ? '4' : '2';
            unitDefaultRentInput.value = '9500';
            unitIsAcCheck.checked = true;
            unitAttachedBathCheck.checked = false;
            if (unitCommonBathCheck) unitCommonBathCheck.checked = false;
            unitHasBalconyCheck.checked = false;
            if (unitHasAcMeterCheck) unitHasAcMeterCheck.checked = false;
            if (unitLastAcMeterReadingInput) unitLastAcMeterReadingInput.value = '0';
            if (unitAcMeterReadingWrap) unitAcMeterReadingWrap.classList.add('d-none');

            duplicateUnitBtn.classList.add('d-none');
            deleteUnitBtn.classList.add('d-none');
        }

        syncBedsVisibilityAndPreview();
        if (unitDrawer) unitDrawer.show();
    }

    unitEditorForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        showBoxError(unitDrawerError, '');

        const name = unitNameInput.value.trim();
        const type = unitTypeInput.value;
        const hasBeds = unitHasBedsCheck.checked;
        const bedCount = hasBeds ? parseInt(unitBedCountInput.value, 10) : 0;
        const defaultRentRaw = unitDefaultRentInput.value.trim();
        const defaultRent = hasBeds && defaultRentRaw !== '' ? Number(defaultRentRaw) : null;

        if (!name) {
            unitEditorForm.classList.add('was-validated');
            showBoxError(unitDrawerError, 'Room number or hall name is required.');
            return;
        }
        if (hasBeds && (isNaN(bedCount) || bedCount < 1 || bedCount > 20)) {
            showBoxError(unitDrawerError, 'Bed count must be between 1 and 20.');
            return;
        }

        const overrides = {};
        if (hasBeds && !bedOverridesContainer.classList.contains('d-none')) {
            const inputs = bedOverridesContainer.querySelectorAll('input[data-bed-label]');
            for (const inp of inputs) {
                const val = inp.value.trim();
                if (val !== '') {
                    const num = Number(val);
                    if (!Number.isFinite(num) || num <= 0) {
                        showBoxError(unitDrawerError, `Rent for Bed ${inp.getAttribute('data-bed-label')} must be greater than 0.`);
                        return;
                    }
                    overrides[inp.getAttribute('data-bed-label')] = num;
                }
            }
        }

        if (hasBeds) {
            if ((defaultRent === null || !Number.isFinite(defaultRent) || defaultRent <= 0) &&
                Object.keys(overrides).length < bedCount) {
                showBoxError(unitDrawerError, 'Monthly rent per bed must be greater than 0.');
                return;
            }
        }

        const payload = {
            type,
            name,
            hasBeds,
            bedCount,
            defaultRent,
            bedRentOverrides: Object.keys(overrides).length > 0 ? overrides : null,
            isAc: unitIsAcCheck.checked,
            hasAttachedBathroom: unitAttachedBathCheck.checked,
            hasCommonBathroom: unitCommonBathCheck ? (!unitAttachedBathCheck.checked && unitCommonBathCheck.checked) : false,
            hasBalcony: unitHasBalconyCheck.checked,
            hasAcMeter: unitHasAcMeterCheck ? unitHasAcMeterCheck.checked : false,
            lastAcMeterReading: unitHasAcMeterCheck && unitHasAcMeterCheck.checked && unitLastAcMeterReadingInput
                ? Number(unitLastAcMeterReadingInput.value || 0)
                : null
        };

        const editId = unitEditorId.value;
        const floorId = unitEditorFloorId.value;
        setBtnLoading(saveUnitBtn, true, 'Saving...');

        try {
            if (editId) {
                await apiRequest(`/ops/setup/units/${editId}`, {
                    method: 'PUT',
                    body: JSON.stringify(payload)
                });
            } else {
                await apiRequest(`/ops/setup/floors/${floorId}/units`, {
                    method: 'POST',
                    body: JSON.stringify(payload)
                });
            }
            if (unitDrawer) unitDrawer.hide();
            await refreshLayout(Number(floorId));
        } catch (err) {
            showBoxError(unitDrawerError, err.message || 'Failed to save unit.');
        } finally {
            setBtnLoading(saveUnitBtn, false);
        }
    });

    duplicateUnitBtn.addEventListener('click', async () => {
        const editId = unitEditorId.value;
        if (!editId) return;
        showBoxError(unitDrawerError, '');
        setBtnLoading(duplicateUnitBtn, true, 'Duplicating...');
        try {
            await apiRequest(`/ops/setup/units/${editId}/duplicate`, {
                method: 'POST',
                body: JSON.stringify({})
            });
            if (unitDrawer) unitDrawer.hide();
            await refreshLayout(Number(unitEditorFloorId.value));
        } catch (err) {
            showBoxError(unitDrawerError, err.message || 'Failed to duplicate unit.');
        } finally {
            setBtnLoading(duplicateUnitBtn, false);
        }
    });

    deleteUnitBtn.addEventListener('click', () => {
        if (!currentEditingUnit) return;
        openConfirmDelete(
            `Delete "${currentEditingUnit.name}" and its ${currentEditingUnit.bedCount} bed(s)? This cannot be undone.`,
            async () => {
                try {
                    await apiRequest(`/ops/setup/units/${currentEditingUnit.id}`, { method: 'DELETE' });
                    if (unitDrawer) unitDrawer.hide();
                    await refreshLayout(state.activeFloorId);
                } catch (err) {
                    showBoxError(unitDrawerError, err.message || 'Failed to delete unit.');
                }
            }
        );
    });

    // =============================
    // Floor Add / Rename / Copy / Delete
    // =============================
    function openFloorModal(floor) {
        showBoxError(floorModalError, '');
        if (floor) {
            floorModalEditId.value = String(floor.id);
            floorModalTitle.textContent = 'Rename / Edit Floor';
            floorLevelInput.value = String(floor.level);
            floorLabelInput.value = floor.label;
            floorLabelAutoMode = false;
        } else {
            const floors = state.layout?.floors || [];
            const nextLevel = floors.length === 0 ? 0 : Math.max(...floors.map((f) => f.level)) + 1;
            floorModalEditId.value = '';
            floorModalTitle.textContent = 'Add Floor';
            floorLevelInput.value = String(nextLevel);
            floorLabelInput.value = defaultFloorLabel(nextLevel);
            floorLabelAutoMode = true;
        }
        if (floorModal) floorModal.show();
    }

    floorLevelInput.addEventListener('input', () => {
        if (!floorLabelAutoMode) return;
        const lvl = parseInt(floorLevelInput.value, 10);
        if (!isNaN(lvl)) {
            floorLabelInput.value = defaultFloorLabel(lvl);
        }
    });

    floorLabelInput.addEventListener('input', () => {
        floorLabelAutoMode = false;
    });

    openAddFloorBtn.addEventListener('click', () => openFloorModal(null));
    emptyAddFloorBtn.addEventListener('click', () => openFloorModal(null));
    renameFloorBtn.addEventListener('click', () => {
        const floor = getActiveFloor();
        if (floor) openFloorModal(floor);
    });

    floorModalForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        showBoxError(floorModalError, '');

        const level = parseInt(floorLevelInput.value, 10);
        const label = floorLabelInput.value.trim();
        if (isNaN(level)) {
            showBoxError(floorModalError, 'Enter a valid integer floor level.');
            return;
        }
        if (!label) {
            showBoxError(floorModalError, 'Floor label is required.');
            return;
        }

        const editId = floorModalEditId.value;
        setBtnLoading(floorModalSubmitBtn, true, 'Saving...');
        try {
            let result;
            if (editId) {
                result = await apiRequest(`/ops/setup/floors/${editId}`, {
                    method: 'PUT',
                    body: JSON.stringify({ level, label })
                });
            } else {
                result = await apiRequest(`/ops/setup/properties/${propertyId}/floors`, {
                    method: 'POST',
                    body: JSON.stringify({ level, label })
                });
            }
            if (floorModal) floorModal.hide();
            await refreshLayout(result?.id || state.activeFloorId);
        } catch (err) {
            showBoxError(floorModalError, err.message || 'Failed to save floor.');
        } finally {
            setBtnLoading(floorModalSubmitBtn, false);
        }
    });

    deleteFloorBtn.addEventListener('click', () => {
        const floor = getActiveFloor();
        if (!floor) return;
        openConfirmDelete(
            `Delete floor "${floor.label}" and all ${floor.unitCount} unit(s) on it? This cannot be undone.`,
            async () => {
                try {
                    await apiRequest(`/ops/setup/floors/${floor.id}`, { method: 'DELETE' });
                    await refreshLayout(null);
                } catch (err) {
                    setGlobalError(err.message || 'Failed to delete floor.');
                }
            }
        );
    });

    openCopyFloorBtn.addEventListener('click', () => {
        const floor = getActiveFloor();
        if (!floor) return;
        showBoxError(copyFloorError, '');
        const floors = state.layout?.floors || [];
        const nextLevel = Math.max(...floors.map((f) => f.level)) + 1;
        copyTargetLevelInput.value = String(nextLevel);
        copyTargetLabelInput.value = defaultFloorLabel(nextLevel);
        copyFloorSourceSummary.textContent = `Copying ${floor.unitCount} unit(s) and ${floor.totalBeds} bed(s) from "${floor.label}".`;
        if (copyFloorModal) copyFloorModal.show();
    });

    copyTargetLevelInput.addEventListener('input', () => {
        const lvl = parseInt(copyTargetLevelInput.value, 10);
        if (!isNaN(lvl)) {
            copyTargetLabelInput.value = defaultFloorLabel(lvl);
        }
    });

    copyFloorModalForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        const floor = getActiveFloor();
        if (!floor) return;
        showBoxError(copyFloorError, '');

        const targetLevel = parseInt(copyTargetLevelInput.value, 10);
        const targetLabel = copyTargetLabelInput.value.trim();
        if (isNaN(targetLevel)) {
            showBoxError(copyFloorError, 'Enter a valid target floor level.');
            return;
        }

        setBtnLoading(copyFloorSubmitBtn, true, 'Copying...');
        try {
            const createdFloor = await apiRequest(`/ops/setup/floors/${floor.id}/copy`, {
                method: 'POST',
                body: JSON.stringify({ targetLevel, targetLabel: targetLabel || null })
            });
            if (copyFloorModal) copyFloorModal.hide();
            await refreshLayout(createdFloor?.id || state.activeFloorId);
        } catch (err) {
            showBoxError(copyFloorError, err.message || 'Failed to copy floor.');
        } finally {
            setBtnLoading(copyFloorSubmitBtn, false);
        }
    });

    // =============================
    // Bulk Add Rooms Modal
    // =============================
    function updateBulkPreview() {
        const prefix = (bulkPrefixInput.value || '').trim();
        const start = parseInt(bulkStartInput.value, 10);
        const end = parseInt(bulkEndInput.value, 10);
        const beds = parseInt(bulkBedCountInput.value, 10) || 1;

        bulkSharingPreview.textContent = `Sharing: ${deriveSharingLabel(true, Math.max(1, Math.min(20, beds)))}`;

        if (isNaN(start) || isNaN(end) || end < start) {
            bulkNamesPreview.textContent = 'Enter a valid range (End # >= Start #).';
            return;
        }
        const total = end - start + 1;
        if (total > 50) {
            bulkNamesPreview.textContent = `${total} rooms selected (max 50 per batch).`;
            return;
        }
        const sample = [];
        for (let i = start; i <= Math.min(end, start + 5); i++) {
            sample.push(`${prefix}${i}`);
        }
        bulkNamesPreview.textContent = total > 6
            ? `Preview (${total} rooms): ${sample.join(', ')} ... ${prefix}${end}`
            : `Preview (${total} rooms): ${sample.join(', ')}`;
    }

    openBulkAddBtn.addEventListener('click', () => {
        const floor = getActiveFloor();
        if (!floor) return;
        showBoxError(bulkAddError, '');
        const base = floor.level > 0 ? floor.level * 100 : 100;
        bulkStartInput.value = String(base + 1);
        bulkEndInput.value = String(base + 3);
        bulkBedCountInput.value = '3';
        bulkAcCheck.checked = true;
        bulkBathCheck.checked = false;
        if (bulkCommonBathCheck) bulkCommonBathCheck.checked = false;
        bulkBalconyCheck.checked = false;
        updateBulkPreview();
        if (bulkAddModal) bulkAddModal.show();
    });

    [bulkPrefixInput, bulkStartInput, bulkEndInput, bulkBedCountInput].forEach((el) => {
        el.addEventListener('input', updateBulkPreview);
    });

    bulkAddForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        const floor = getActiveFloor();
        if (!floor) return;
        showBoxError(bulkAddError, '');

        const startNumber = parseInt(bulkStartInput.value, 10);
        const endNumber = parseInt(bulkEndInput.value, 10);
        const bedCount = parseInt(bulkBedCountInput.value, 10);
        const defaultRent = Number(bulkRentInput.value);

        if (isNaN(startNumber) || isNaN(endNumber) || endNumber < startNumber) {
            showBoxError(bulkAddError, 'End number must be greater than or equal to start number.');
            return;
        }
        if (isNaN(bedCount) || bedCount < 1 || bedCount > 20) {
            showBoxError(bulkAddError, 'Bed count must be between 1 and 20.');
            return;
        }
        if (!Number.isFinite(defaultRent) || defaultRent <= 0) {
            showBoxError(bulkAddError, 'Rent per bed must be greater than 0.');
            return;
        }

        setBtnLoading(bulkAddSubmitBtn, true, 'Creating...');
        try {
            await apiRequest(`/ops/setup/floors/${floor.id}/units/bulk`, {
                method: 'POST',
                body: JSON.stringify({
                    type: 'Room',
                    prefix: bulkPrefixInput.value.trim() || null,
                    startNumber,
                    endNumber,
                    hasBeds: true,
                    bedCount,
                    defaultRent,
                    isAc: bulkAcCheck.checked,
                    hasAttachedBathroom: bulkBathCheck.checked,
                    hasCommonBathroom: bulkCommonBathCheck ? (!bulkBathCheck.checked && bulkCommonBathCheck.checked) : false,
                    hasBalcony: bulkBalconyCheck.checked,
                    hasAcMeter: bulkHasAcMeterCheck ? bulkHasAcMeterCheck.checked : false
                })
            });
            if (bulkAddModal) bulkAddModal.hide();
            await refreshLayout(floor.id);
        } catch (err) {
            showBoxError(bulkAddError, err.message || 'Failed to bulk create rooms.');
        } finally {
            setBtnLoading(bulkAddSubmitBtn, false);
        }
    });

    // =============================
    // Confirm Delete Modal
    // =============================
    function openConfirmDelete(message, actionFn) {
        confirmDeleteMessage.textContent = message;
        state.pendingDeleteAction = actionFn;
        if (confirmDeleteModal) confirmDeleteModal.show();
    }

    confirmDeleteActionBtn.addEventListener('click', async () => {
        if (!state.pendingDeleteAction) return;
        const fn = state.pendingDeleteAction;
        state.pendingDeleteAction = null;
        setBtnLoading(confirmDeleteActionBtn, true, 'Deleting...');
        try {
            await fn();
        } finally {
            setBtnLoading(confirmDeleteActionBtn, false);
            if (confirmDeleteModal) confirmDeleteModal.hide();
        }
    });

    // Initial render
    renderLayout();
})();
