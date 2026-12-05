/** 展示层格式化工具 */

/** 时间：后端返回 ISO 字符串，转成「MM-dd HH:mm」 */
function shortTime(value) {
  if (!value) return '--';

  const text = String(value).replace('T', ' ');
  // 已经是 yyyy-MM-dd HH:mm:ss 这种就直接截
  if (/^\d{4}-\d{2}-\d{2} \d{2}:\d{2}/.test(text)) {
    return text.substring(5, 16);
  }

  const d = new Date(value);
  if (isNaN(d.getTime())) return '--';

  const pad = n => (n < 10 ? '0' + n : '' + n);
  return pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + ' ' + pad(d.getHours()) + ':' + pad(d.getMinutes());
}

/** 完整时间 */
function fullTime(value) {
  if (!value) return '--';

  const text = String(value).replace('T', ' ');
  if (/^\d{4}-\d{2}-\d{2} \d{2}:\d{2}/.test(text)) return text.substring(0, 19);

  const d = new Date(value);
  if (isNaN(d.getTime())) return '--';

  const pad = n => (n < 10 ? '0' + n : '' + n);
  return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate())
       + ' ' + pad(d.getHours()) + ':' + pad(d.getMinutes()) + ':' + pad(d.getSeconds());
}

/** 数值：按位数保留，空值显示 -- */
function num(value, digits) {
  if (value === null || value === undefined || value === '') return '--';
  const n = Number(value);
  if (isNaN(n)) return '--';
  return n.toFixed(digits === undefined ? 1 : digits);
}

/** 报警级别文字 */
function levelText(level) {
  if (level === 3) return '严重';
  if (level === 2) return '警告';
  return '提示';
}

/** 报警级别对应的标签样式类 */
function levelClass(level) {
  if (level === 3) return 'tag-red';
  if (level === 2) return 'tag-orange';
  return 'tag-blue';
}

/** 报警状态文字 */
function statusText(status) {
  if (status === 1) return '已处理';
  if (status === 2) return '已忽略';
  if (status === 3) return '已恢复';
  return '未处理';
}

function statusClass(status) {
  if (status === 1) return 'tag-green';
  if (status === 2) return 'tag-gray';
  if (status === 3) return 'tag-blue';
  return 'tag-red';
}

module.exports = {
  shortTime,
  fullTime,
  num,
  levelText,
  levelClass,
  statusText,
  statusClass
};
