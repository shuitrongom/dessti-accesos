const fs = require('fs')
const path = require('path')

/**
 * Extiende app.json: agrega las credenciales de Firebase solo si el archivo existe,
 * para que los builds sin push (pruebas) no fallen y los de producción las incluyan.
 */
module.exports = ({ config }) => {
  const android = { ...config.android }
  if (fs.existsSync(path.join(__dirname, 'google-services.json'))) {
    android.googleServicesFile = './google-services.json'
  }
  return { ...config, android }
}
