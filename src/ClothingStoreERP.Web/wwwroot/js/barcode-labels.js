(() => {
    "use strict";

    // EAN-13 tables
    const EAN_L = [
        "0001101", "0011001", "0010011", "0111101", "0100011",
        "0110001", "0101111", "0111011", "0110111", "0001011"
    ];
    const EAN_G = [
        "0100111", "0110011", "0011011", "0100001", "0011101",
        "0111001", "0000101", "0010001", "0001001", "0010111"
    ];
    const EAN_R = [
        "1110010", "1100110", "1101100", "1000010", "1011100",
        "1001110", "1010000", "1000100", "1001000", "1110100"
    ];
    const EAN_PARITY = [
        "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG",
        "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"
    ];

    // Standard Code 128 patterns (bar/space widths, indices 0..106)
    const CODE128_PATTERNS = [
        "212222","222122","222221","121223","121322","131222","122213","122312","132212","221213",
        "221312","231212","112232","122132","122231","113222","123122","123221","223211","221132",
        "221231","213212","223112","312131","311222","321122","321221","312212","322112","322211",
        "212123","212321","232121","111323","131123","131321","112313","132113","132311","211313",
        "231113","231311","112133","112331","132131","113123","113321","133121","313121","211331",
        "231131","213113","213311","213131","311123","311321","331121","312113","312311","332111",
        "314111","221411","431111","111224","111422","121124","121421","141122","141221","112214",
        "112412","122114","122411","142112","142211","241211","221114","413111","241112","134111",
        "111242","121142","121241","114212","124112","124211","411212","421112","421211","212141",
        "214121","412121","111143","111341","131141","114113","114311","411113","411311","113141",
        "114131","311141","411131","211412","211214","211232","2331112"
    ];

    const isValidEan13 = (value) => {
        if (!/^\d{13}$/.test(value)) {
            return false;
        }
        let sum = 0;
        for (let i = 0; i < 12; i += 1) {
            const d = Number(value[i]);
            sum += i % 2 === 0 ? d : d * 3;
        }
        const check = (10 - (sum % 10)) % 10;
        return check === Number(value[12]);
    };

    const createSvgElement = (tag, attrs) => {
        const el = document.createElementNS("http://www.w3.org/2000/svg", tag);
        Object.entries(attrs).forEach(([k, v]) => el.setAttribute(k, String(v)));
        return el;
    };

    const renderEan13Svg = (value) => {
        const first = Number(value[0]);
        const parity = EAN_PARITY[first];
        let bits = "101";
        for (let i = 1; i <= 6; i += 1) {
            const d = Number(value[i]);
            bits += parity[i - 1] === "L" ? EAN_L[d] : EAN_G[d];
        }
        bits += "01010";
        for (let i = 7; i <= 12; i += 1) {
            bits += EAN_R[Number(value[i])];
        }
        bits += "101";

        const quiet = 9;
        const barH = 38;
        const guardH = 44;
        const totalW = bits.length + quiet * 2;
        const svg = createSvgElement("svg", {
            viewBox: `0 0 ${totalW} 54`,
            class: "barcode-svg",
            preserveAspectRatio: "xMidYMid meet",
            role: "img",
            "aria-label": value
        });

        let i = 0;
        while (i < bits.length) {
            if (bits[i] === "1") {
                const start = i;
                while (i < bits.length && bits[i] === "1") {
                    i += 1;
                }
                const isGuard = start < 3 || (start >= 45 && start < 50) || start >= 92;
                svg.appendChild(createSvgElement("rect", {
                    x: quiet + start,
                    y: 0,
                    width: i - start,
                    height: isGuard ? guardH : barH,
                    fill: "#000"
                }));
            } else {
                i += 1;
            }
        }

        const textAttrs = {
            y: 52,
            fill: "#000",
            "font-family": "monospace",
            "font-size": 9,
            "font-weight": "600"
        };
        const t0 = createSvgElement("text", { ...textAttrs, x: 4, "text-anchor": "middle" });
        t0.textContent = value[0];
        svg.appendChild(t0);

        const t1 = createSvgElement("text", { ...textAttrs, x: quiet + 24, "text-anchor": "middle" });
        t1.textContent = value.slice(1, 7);
        svg.appendChild(t1);

        const t2 = createSvgElement("text", { ...textAttrs, x: quiet + 71, "text-anchor": "middle" });
        t2.textContent = value.slice(7, 13);
        svg.appendChild(t2);

        return svg;
    };

    const renderCode128BSvg = (rawValue) => {
        const sanitized = String(rawValue || "").replace(/[^\x20-\x7E]/g, "");
        const value = sanitized.length > 0 ? sanitized : "SKU";

        const codes = [104]; // Start Code B
        let checksum = 104;
        for (let i = 0; i < value.length; i += 1) {
            const code = value.charCodeAt(i) - 32;
            codes.push(code);
            checksum += code * (i + 1);
        }
        codes.push(checksum % 103);
        codes.push(106); // Stop

        const quiet = 10;
        let x = quiet;
        const barH = 38;
        const bars = [];

        codes.forEach((code) => {
            const pattern = CODE128_PATTERNS[code];
            for (let i = 0; i < pattern.length; i += 1) {
                const width = Number(pattern[i]);
                if (i % 2 === 0) {
                    bars.push({ x, width });
                }
                x += width;
            }
        });

        const totalW = x + quiet;
        const svg = createSvgElement("svg", {
            viewBox: `0 0 ${totalW} 52`,
            class: "barcode-svg",
            preserveAspectRatio: "xMidYMid meet",
            role: "img",
            "aria-label": value
        });

        bars.forEach((bar) => {
            svg.appendChild(createSvgElement("rect", {
                x: bar.x,
                y: 0,
                width: bar.width,
                height: barH,
                fill: "#000"
            }));
        });

        const label = createSvgElement("text", {
            x: totalW / 2,
            y: 50,
            fill: "#000",
            "font-family": "monospace",
            "font-size": 10,
            "font-weight": "600",
            "text-anchor": "middle"
        });
        label.textContent = value;
        svg.appendChild(label);

        return svg;
    };

    const renderBarcodeSvg = (value) => {
        const trimmed = String(value || "").trim();
        return isValidEan13(trimmed) ? renderEan13Svg(trimmed) : renderCode128BSvg(trimmed);
    };

    const init = () => {
        const root = document.getElementById("barcode-labels-app");
        if (!root) {
            return;
        }

        const preview = document.getElementById("labels-preview");
        const emptyMsg = document.getElementById("labels-empty-preview");
        const totalBadge = document.getElementById("labels-total-count");
        const sizeSelect = document.getElementById("label-size-select");
        const storeNameInput = document.getElementById("label-store-name");
        const showProductChk = document.getElementById("toggle-product-name");
        const showAttrsChk = document.getElementById("toggle-attributes");
        const showPriceChk = document.getElementById("toggle-price");
        const showSkuChk = document.getElementById("toggle-sku");
        const bulkCopiesInput = document.getElementById("bulk-copies-input");
        const bulkCopiesBtn = document.getElementById("bulk-copies-btn");
        const printBtn = document.getElementById("print-labels-btn");
        const currencyLabel = root.dataset.currency || "EGP";
        const copyInputs = Array.from(root.querySelectorAll("[data-label-copies]"));

        const rebuild = () => {
            if (!preview) {
                return;
            }

            const size = sizeSelect ? sizeSelect.value : "50x25";
            preview.className = `labels-sheet size-${size}`;
            preview.innerHTML = "";

            const storeName = storeNameInput ? storeNameInput.value.trim() : "";
            const showProduct = showProductChk ? showProductChk.checked : true;
            const showAttrs = showAttrsChk ? showAttrsChk.checked : true;
            const showPrice = showPriceChk ? showPriceChk.checked : true;
            const showSku = showSkuChk ? showSkuChk.checked : true;

            let total = 0;
            const fragment = document.createDocumentFragment();

            copyInputs.forEach((input) => {
                const raw = parseInt(input.value, 10);
                const count = Number.isFinite(raw) ? Math.max(0, Math.min(500, raw)) : 0;
                if (count === 0) {
                    return;
                }

                const productName = input.dataset.productName || "";
                const sku = input.dataset.sku || "";
                const code = input.dataset.code || sku;
                const price = input.dataset.price || "0.00";
                const attrs = [input.dataset.size, input.dataset.color, input.dataset.unit]
                    .map((s) => (s || "").trim())
                    .filter((s) => s.length > 0)
                    .join(" · ");

                for (let c = 0; c < count; c += 1) {
                    const card = document.createElement("div");
                    card.className = "barcode-label-card";

                    if (storeName) {
                        const storeEl = document.createElement("div");
                        storeEl.className = "lbl-store";
                        storeEl.textContent = storeName;
                        card.appendChild(storeEl);
                    }

                    if (showProduct && productName) {
                        const prodEl = document.createElement("div");
                        prodEl.className = "lbl-product";
                        prodEl.textContent = productName;
                        card.appendChild(prodEl);
                    }

                    if (showAttrs && attrs) {
                        const attrEl = document.createElement("div");
                        attrEl.className = "lbl-attrs";
                        attrEl.textContent = attrs;
                        card.appendChild(attrEl);
                    }

                    const codeWrap = document.createElement("div");
                    codeWrap.className = "lbl-barcode";
                    codeWrap.appendChild(renderBarcodeSvg(code));
                    card.appendChild(codeWrap);

                    if (showPrice || (showSku && sku)) {
                        const footer = document.createElement("div");
                        footer.className = "lbl-footer";

                        if (showSku && sku) {
                            const skuEl = document.createElement("span");
                            skuEl.className = "lbl-sku";
                            skuEl.textContent = sku;
                            footer.appendChild(skuEl);
                        }

                        if (showPrice) {
                            const priceEl = document.createElement("span");
                            priceEl.className = "lbl-price";
                            priceEl.textContent = `${price} ${currencyLabel}`;
                            footer.appendChild(priceEl);
                        }

                        card.appendChild(footer);
                    }

                    fragment.appendChild(card);
                    total += 1;
                }
            });

            preview.appendChild(fragment);
            if (totalBadge) {
                totalBadge.textContent = String(total);
            }
            if (emptyMsg) {
                emptyMsg.classList.toggle("d-none", total > 0);
            }
            if (printBtn) {
                printBtn.disabled = total === 0;
            }
        };

        const controls = [sizeSelect, storeNameInput, showProductChk, showAttrsChk, showPriceChk, showSkuChk, ...copyInputs];
        controls.forEach((el) => {
            if (!el) return;
            el.addEventListener("input", rebuild);
            el.addEventListener("change", rebuild);
        });

        if (bulkCopiesBtn && bulkCopiesInput) {
            bulkCopiesBtn.addEventListener("click", () => {
                const raw = parseInt(bulkCopiesInput.value, 10);
                const count = Number.isFinite(raw) ? Math.max(0, Math.min(500, raw)) : 0;
                copyInputs.forEach((input) => {
                    input.value = String(count);
                });
                rebuild();
            });
        }

        if (printBtn) {
            printBtn.addEventListener("click", () => {
                window.print();
            });
        }

        rebuild();
    };

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();
