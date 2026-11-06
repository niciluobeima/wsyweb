const { get, post } = require('../../utils/request');
const fmt = require('../../utils/format');

Page({
  data: {
    deviceId: 0,
    loading: true,
    device: null,
    items: [],
    activeTypeId: 0,
    chartLoading: false,
    chartEmpty: true,
    rangeIndex: 1,
    ranges: [
      { label: '6小时', hours: 6 },
      { label: '12小时', hours: 12 },
      { label: '24小时', hours: 24 }
    ]
  },

  onLoad(options) {
    const deviceId = parseInt(options.id, 10) || 0;
    this.setData({ deviceId });

    if (deviceId > 0) {
      this.load();
    }
  },

  onPullDownRefresh() {
    this.load().then(() => wx.stopPullDownRefresh());
  },

  onShow() {
    // 从后台返回时刷新一次，保证数据是新的
    if (this.data.deviceId > 0 && !this.data.loading) {
      this.load();
    }
  },

  load() {
    this.setData({ loading: true });

    return get('/api/Mini/device/' + this.data.deviceId)
      .then(device => {
        const items = (device.items || []).map(item => ({
          monTypeId: item.monTypeId,
          typeName: item.typeName,
          unit: item.unit,
          valueText: item.displayValue,
          isAlarm: item.isAlarm,
          minText: item.minValue === null ? '—' : fmt.num(item.minValue, item.decimalDigits),
          maxText: item.maxValue === null ? '—' : fmt.num(item.maxValue, item.decimalDigits)
        }));

        const activeTypeId = items.length ? items[0].monTypeId : 0;

        this.setData({
          device: {
            deviceName: device.deviceName,
            deviceNo: device.deviceNo,
            areaName: device.areaName || '未分区',
            deviceTypeName: device.deviceTypeName,
            installAddress: device.installAddress || '',
            onlineStatus: device.onlineStatus,
            lastText: fmt.fullTime(device.lastDataTime)
          },
          items,
          activeTypeId,
          loading: false
        });

        if (activeTypeId > 0) {
          this.loadHistory(activeTypeId);
        }
      })
      .catch(err => {
        this.setData({ loading: false });
        wx.showToast({ title: err.message || '加载失败', icon: 'none' });
      });
  },

  /** 切换指标 */
  onSwitchType(e) {
    const monTypeId = e.currentTarget.dataset.id;
    if (monTypeId === this.data.activeTypeId) return;

    this.setData({ activeTypeId: monTypeId });
    this.loadHistory(monTypeId);
  },

  /** 切换时间范围 */
  onSwitchRange(e) {
    const index = parseInt(e.currentTarget.dataset.index, 10);
    this.setData({ rangeIndex: index });
    this.loadHistory(this.data.activeTypeId);
  },

  loadHistory(monTypeId) {
    if (!monTypeId) return Promise.resolve();

    const hours = this.data.ranges[this.data.rangeIndex].hours;
    const now = new Date();
    const begin = new Date(now.getTime() - hours * 3600 * 1000);

    this.setData({ chartLoading: true });

    return get('/api/Mini/history', {
      deviceId: this.data.deviceId,
      monTypeId,
      beginTime: this.formatForApi(begin),
      endTime: this.formatForApi(now)
    })
      .then(data => {
        const labels = (data && data.labels) || [];
        const values = (data && data.values) || [];

        this.setData({
          chartLoading: false,
          chartEmpty: values.length < 2
        });

        this.drawChart(labels, values);
      })
      .catch(() => {
        this.setData({ chartLoading: false, chartEmpty: true });
      });
  },

  formatForApi(date) {
    const pad = n => (n < 10 ? '0' + n : '' + n);
    return date.getFullYear() + '-' + pad(date.getMonth() + 1) + '-' + pad(date.getDate())
         + 'T' + pad(date.getHours()) + ':' + pad(date.getMinutes()) + ':00';
  },

  /**
   * 用 canvas 2d 画折线。
   * 没用第三方图表库，是因为小程序里引 echarts 要几十 KB，
   * 而这里只要一条折线 + 四个网格，手写更轻。
   */
  drawChart(labels, values) {
    const query = wx.createSelectorQuery().in(this);

    query.select('#chart').fields({ node: true, size: true }).exec(res => {
      if (!res || !res[0] || !res[0].node) return;

      const canvas = res[0].node;
      const ctx = canvas.getContext('2d');
      const width = res[0].width;
      const height = res[0].height;

      let dpr = 2;
      try {
        dpr = (wx.getWindowInfo ? wx.getWindowInfo() : wx.getSystemInfoSync()).pixelRatio || 2;
      } catch (e) {
        dpr = 2;
      }

      canvas.width = width * dpr;
      canvas.height = height * dpr;
      ctx.scale(dpr, dpr);
      ctx.clearRect(0, 0, width, height);

      if (!values || values.length < 2) {
        ctx.fillStyle = '#cbd5e1';
        ctx.font = '13px sans-serif';
        ctx.textAlign = 'center';
        ctx.fillText('该时间段数据不足', width / 2, height / 2);
        return;
      }

      const padding = { left: 42, right: 14, top: 16, bottom: 26 };
      const chartW = width - padding.left - padding.right;
      const chartH = height - padding.top - padding.bottom;

      // 纵轴范围（上下各留 10%）
      let min = Math.min.apply(null, values);
      let max = Math.max.apply(null, values);
      if (min === max) { min -= 1; max += 1; }
      const span = max - min;
      min -= span * 0.1;
      max += span * 0.1;

      const xOf = i => padding.left + (chartW * i) / (values.length - 1);
      const yOf = v => padding.top + chartH - ((v - min) / (max - min)) * chartH;

      // 网格 + 纵轴刻度
      ctx.strokeStyle = '#f1f5f9';
      ctx.lineWidth = 1;
      ctx.fillStyle = '#94a3b8';
      ctx.font = '10px sans-serif';
      ctx.textAlign = 'right';

      for (let i = 0; i <= 4; i++) {
        const y = padding.top + (chartH * i) / 4;
        const value = max - ((max - min) * i) / 4;

        ctx.beginPath();
        ctx.moveTo(padding.left, y);
        ctx.lineTo(width - padding.right, y);
        ctx.stroke();

        ctx.fillText(value.toFixed(1), padding.left - 8, y + 3);
      }

      // 面积填充
      const gradient = ctx.createLinearGradient(0, padding.top, 0, padding.top + chartH);
      gradient.addColorStop(0, 'rgba(37,99,235,0.20)');
      gradient.addColorStop(1, 'rgba(37,99,235,0.01)');

      ctx.beginPath();
      ctx.moveTo(xOf(0), yOf(values[0]));
      for (let i = 1; i < values.length; i++) {
        ctx.lineTo(xOf(i), yOf(values[i]));
      }
      ctx.lineTo(xOf(values.length - 1), padding.top + chartH);
      ctx.lineTo(xOf(0), padding.top + chartH);
      ctx.closePath();
      ctx.fillStyle = gradient;
      ctx.fill();

      // 折线
      ctx.beginPath();
      ctx.moveTo(xOf(0), yOf(values[0]));
      for (let i = 1; i < values.length; i++) {
        ctx.lineTo(xOf(i), yOf(values[i]));
      }
      ctx.strokeStyle = '#2563eb';
      ctx.lineWidth = 1.8;
      ctx.lineJoin = 'round';
      ctx.stroke();

      // 最后一个点标出来
      const lastX = xOf(values.length - 1);
      const lastY = yOf(values[values.length - 1]);

      ctx.beginPath();
      ctx.arc(lastX, lastY, 3.2, 0, Math.PI * 2);
      ctx.fillStyle = '#2563eb';
      ctx.fill();

      // 横轴时间标签：首、中、尾
      ctx.fillStyle = '#94a3b8';
      ctx.font = '10px sans-serif';
      ctx.textAlign = 'left';
      ctx.fillText(labels[0] || '', padding.left, height - 8);

      ctx.textAlign = 'center';
      const mid = Math.floor(labels.length / 2);
      ctx.fillText(labels[mid] || '', padding.left + chartW / 2, height - 8);

      ctx.textAlign = 'right';
      ctx.fillText(labels[labels.length - 1] || '', width - padding.right, height - 8);
    });
  },

  onHandleAlarm() {
    // 从详情页快速去报警页
    wx.switchTab({ url: '/pages/alarm/index' });
  }
});
