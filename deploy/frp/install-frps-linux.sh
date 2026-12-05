#!/usr/bin/env bash
# =====================================================================
#  Install frps on Ubuntu / Debian (cloud server).
#  Usage:
#    1) unzip frp_*_linux_amd64.tar.gz  ->  gets frps
#    2) put frps + frps.toml in the same folder as this script
#    3) sudo bash install-frps-linux.sh
# =====================================================================
set -euo pipefail

cd "$(dirname "$0")"

if [ ! -f frps ]; then echo "[ERROR] frps binary not found in $(pwd)"; exit 1; fi
if [ ! -f frps.toml ]; then echo "[ERROR] frps.toml not found in $(pwd)"; exit 1; fi

echo "[1/5] install binary -> /usr/local/bin/frps"
install -m 755 frps /usr/local/bin/frps

echo "[2/5] install config -> /etc/frp/frps.toml"
mkdir -p /etc/frp
install -m 644 frps.toml /etc/frp/frps.toml
mkdir -p /var/log/frp

echo "[3/5] verify config"
/usr/local/bin/frps verify -c /etc/frp/frps.toml

echo "[4/5] create systemd unit"
cat > /etc/systemd/system/frps.service <<'UNIT'
[Unit]
Description=frp server (cloud gateway)
After=network.target

[Service]
Type=simple
ExecStart=/usr/local/bin/frps -c /etc/frp/frps.toml
Restart=always
RestartSec=5
LimitNOFILE=1048576

[Install]
WantedBy=multi-user.target
UNIT

echo "[5/5] enable and start"
systemctl daemon-reload
systemctl enable frps
systemctl restart frps
sleep 2
systemctl --no-pager --lines=5 status frps || true

echo
echo "Done. Check:"
echo "  ss -lntp | grep -E '7001|443'"
echo "  curl -s -o /dev/null -w '%{http_code}\\n' http://127.0.0.1:7500   (302/200 = dashboard up)"
echo
echo "Remember: open 443 (public) and 7001 (factory egress IP only) in the cloud firewall."
