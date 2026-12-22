(function () {
    "use strict";

    function initDashboardCharts() {
        var containers = document.querySelectorAll("[data-dash-chart]");
        containers.forEach(function (container) {
            var tooltip = container.querySelector("[data-dash-tooltip]");
            var hits = container.querySelectorAll("[data-dash-bar-hit]");
            if (!tooltip || hits.length === 0) {
                return;
            }

            var labelEl = tooltip.querySelector("[data-dash-tt-label]");
            var salesEl = tooltip.querySelector("[data-dash-tt-sales]");
            var purchasesEl = tooltip.querySelector("[data-dash-tt-purchases]");

            function showTooltip(hit) {
                if (labelEl) {
                    labelEl.textContent = hit.getAttribute("data-label") || "";
                }
                if (salesEl) {
                    salesEl.textContent = hit.getAttribute("data-sales") || "";
                }
                if (purchasesEl) {
                    purchasesEl.textContent = hit.getAttribute("data-purchases") || "";
                }

                var colIndex = hit.getAttribute("data-index");
                container.querySelectorAll(".dash-chart-group").forEach(function (g) {
                    g.classList.toggle("is-active", g.getAttribute("data-index") === colIndex);
                });

                tooltip.hidden = false;

                var containerRect = container.getBoundingClientRect();
                var hitRect = hit.getBoundingClientRect();
                var tooltipWidth = tooltip.offsetWidth || 168;
                var centerX = hitRect.left - containerRect.left + hitRect.width / 2;
                var left = centerX - tooltipWidth / 2;
                var minLeft = 8;
                var maxLeft = Math.max(minLeft, containerRect.width - tooltipWidth - 8);

                if (left < minLeft) {
                    left = minLeft;
                } else if (left > maxLeft) {
                    left = maxLeft;
                }

                tooltip.style.left = Math.round(left) + "px";
                tooltip.style.right = "auto";
                tooltip.style.top = "8px";
            }

            function hideTooltip() {
                tooltip.hidden = true;
                container.querySelectorAll(".dash-chart-group.is-active").forEach(function (g) {
                    g.classList.remove("is-active");
                });
            }

            hits.forEach(function (hit) {
                hit.addEventListener("mouseenter", function () {
                    showTooltip(hit);
                });
                hit.addEventListener("focus", function () {
                    showTooltip(hit);
                });
                hit.addEventListener("mouseleave", hideTooltip);
                hit.addEventListener("blur", hideTooltip);
            });

            container.addEventListener("mouseleave", hideTooltip);
        });
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", initDashboardCharts);
    } else {
        initDashboardCharts();
    }
})();
