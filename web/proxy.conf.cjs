const port = process.env.ESTR_WEB_API_PORT || '5080';
if (!/^[1-9]\d{0,4}$/.test(port) || Number(port) > 65535) {
  throw new Error('ESTR_WEB_API_PORT must be a local port.');
}
module.exports = {
  '/v1/**': {
    target: 'http://127.0.0.1:' + port,
    headers: { host: 'shabeel.localhost' },
    changeOrigin: false
  }
};
