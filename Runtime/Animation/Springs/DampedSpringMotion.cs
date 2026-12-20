// This file is an altered version of Ryan Juckett's "Damped Springs" source code: ported from C++ to C#, the motion
// parameters turned into a struct that calculates and applies itself.
// Source: https://www.ryanjuckett.com/damped-springs/
/******************************************************************************
  Copyright (c) 2008-2012 Ryan Juckett
  http://www.ryanjuckett.com/

  This software is provided 'as-is', without any express or implied
  warranty. In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.

  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.

  3. This notice may not be removed or altered from any source
     distribution.
******************************************************************************/

using UnityEngine;

namespace Hobbitowo.Animation.Springs
{
    /// <summary>
    /// The exact motion of a damped spring over one time step, so the step's size doesn't change where the spring ends up.
    /// Good for any number of springs that share the step, frequency and damping.
    /// </summary>
    public readonly struct DampedSpringMotion
    {
        // newPos = posPos * oldPos + posVel * oldVel, newVel = velPos * oldPos + velVel * oldVel (relative to the target)
        private readonly float _posPos, _posVel, _velPos, _velVel;

        private DampedSpringMotion(float posPos, float posVel, float velPos, float velVel)
        {
            _posPos = posPos;
            _posVel = posVel;
            _velPos = velPos;
            _velVel = velVel;
        }

        /// <param name="deltaTime">Time step to advance.</param>
        /// <param name="angularFrequency">How fast the spring oscillates, radians per second; 0 = it keeps its velocity and ignores the target.</param>
        /// <param name="dampingRatio">How fast the motion decays: below 1 it overshoots, at 1 it arrives soonest without overshooting, above 1 it crawls.</param>
        public static DampedSpringMotion Calculate(float deltaTime, float angularFrequency, float dampingRatio)
        {
            const float epsilon = 0.0001f;

            dampingRatio = Mathf.Max(dampingRatio, 0f);
            if (angularFrequency < epsilon) return new DampedSpringMotion(1f, 0f, 0f, 1f);

            if (dampingRatio > 1f + epsilon) // over-damped
            {
                float za = -angularFrequency * dampingRatio;
                float zb = angularFrequency * Mathf.Sqrt(dampingRatio * dampingRatio - 1f);
                float z1 = za - zb;
                float z2 = za + zb;

                float e1 = Mathf.Exp(z1 * deltaTime);
                float e2 = Mathf.Exp(z2 * deltaTime);

                float invTwoZb = 1f / (2f * zb); // = 1 / (z2 - z1)
                float e1OverTwoZb = e1 * invTwoZb;
                float e2OverTwoZb = e2 * invTwoZb;
                float z1e1OverTwoZb = z1 * e1OverTwoZb;
                float z2e2OverTwoZb = z2 * e2OverTwoZb;

                return new DampedSpringMotion(
                    e1OverTwoZb * z2 - z2e2OverTwoZb + e2,
                    -e1OverTwoZb + e2OverTwoZb,
                    (z1e1OverTwoZb - z2e2OverTwoZb + e2) * z2,
                    -z1e1OverTwoZb + z2e2OverTwoZb);
            }

            if (dampingRatio < 1f - epsilon) // under-damped
            {
                float omegaZeta = angularFrequency * dampingRatio;
                float alpha = angularFrequency * Mathf.Sqrt(1f - dampingRatio * dampingRatio);

                float exp = Mathf.Exp(-omegaZeta * deltaTime);
                float expSin = exp * Mathf.Sin(alpha * deltaTime);
                float expCos = exp * Mathf.Cos(alpha * deltaTime);
                float invAlpha = 1f / alpha;
                float expOmegaZetaSinOverAlpha = expSin * omegaZeta * invAlpha;

                return new DampedSpringMotion(
                    expCos + expOmegaZetaSinOverAlpha,
                    expSin * invAlpha,
                    -expSin * alpha - omegaZeta * expOmegaZetaSinOverAlpha,
                    expCos - expOmegaZetaSinOverAlpha);
            }

            // critically damped
            float expTerm = Mathf.Exp(-angularFrequency * deltaTime);
            float timeExp = deltaTime * expTerm;
            float timeExpFreq = timeExp * angularFrequency;
            return new DampedSpringMotion(
                timeExpFreq + expTerm,
                timeExp,
                -angularFrequency * timeExpFreq,
                -timeExpFreq + expTerm);
        }

        /// <summary>Moves a spring at <paramref name="position"/> by this step toward <paramref name="target"/>.</summary>
        public void Apply(ref float position, ref float velocity, float target)
        {
            float oldPosition = position - target;
            float oldVelocity = velocity;
            position = oldPosition * _posPos + oldVelocity * _posVel + target;
            velocity = oldPosition * _velPos + oldVelocity * _velVel;
        }
    }
}
