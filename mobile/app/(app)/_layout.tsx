import { Ionicons } from '@expo/vector-icons'
import { Tabs } from 'expo-router'
import type { ColorValue } from 'react-native'
import { colors } from '../../src/ui/theme'

type IconName = React.ComponentProps<typeof Ionicons>['name']

const tab = (title: string, active: IconName, idle: IconName) => ({
  title,
  tabBarIcon: ({ focused, color }: { focused: boolean; color: ColorValue }) => <Ionicons name={focused ? active : idle} size={23} color={color as string} />,
})

export default function AppTabs() {
  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        tabBarActiveTintColor: colors.accent,
        tabBarInactiveTintColor: colors.faint,
        tabBarStyle: { backgroundColor: '#060E2E', borderTopColor: 'rgba(255,255,255,0.1)', height: 84, paddingTop: 6 },
        tabBarLabelStyle: { fontSize: 11, fontWeight: '700' },
        sceneStyle: { backgroundColor: colors.bg },
      }}
    >
      <Tabs.Screen name="index" options={tab('Registro', 'finger-print', 'finger-print-outline')} />
      <Tabs.Screen name="access" options={tab('Accesos', 'time', 'time-outline')} />
      <Tabs.Screen name="history" options={tab('Asistencia', 'calendar', 'calendar-outline')} />
      <Tabs.Screen name="incidences" options={tab('Incidencias', 'document-text', 'document-text-outline')} />
      <Tabs.Screen name="profile" options={tab('Perfil', 'person-circle', 'person-circle-outline')} />
    </Tabs>
  )
}
